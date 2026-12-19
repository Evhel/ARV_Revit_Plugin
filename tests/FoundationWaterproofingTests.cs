using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.Productivity;
namespace Autodesk.Revit.DB
{
    public class XYZ
    {
        public double X,Y,Z;public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
        public static XYZ operator +(XYZ a,XYZ b)=>new XYZ(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static XYZ operator -(XYZ a)=>new XYZ(-a.X,-a.Y,-a.Z);
        public static XYZ operator *(double k,XYZ a)=>new XYZ(k*a.X,k*a.Y,k*a.Z);
    }
    public class Transform
    {
        public XYZ X=new XYZ(1,0,0),Y=new XYZ(0,1,0),Z=new XYZ(0,0,1),Origin=new XYZ(0,0,0);
        public static Transform Identity=>new Transform();
        public static Transform CreateTranslation(XYZ value)=>new Transform{Origin=value};
        public XYZ OfVector(XYZ p)=>p.X*X+p.Y*Y+p.Z*Z;
        public XYZ OfPoint(XYZ p)=>OfVector(p)+Origin;
        public Transform Multiply(Transform other)=>new Transform{X=OfVector(other.X),Y=OfVector(other.Y),Z=OfVector(other.Z),Origin=OfPoint(other.Origin)};
    }
    public class BoundingBoxXYZ:IDisposable{public XYZ Min,Max;public Transform Transform=Transform.Identity;public void Dispose(){}}
    public class GeometryObject{}
    public class GeometryElement:List<GeometryObject>{public GeometryElement(){}public GeometryElement(IEnumerable<GeometryObject> items):base(items){}}
    public class GeometryInstance:GeometryObject{public Transform Transform=Transform.Identity;public GeometryElement Geometry;public GeometryElement GetSymbolGeometry()=>Geometry;}
    public class FaceCount{public int Size;}
    public class Solid:GeometryObject,IDisposable
    {
        public FaceCount Faces=new FaceCount();public double StoredVolume;public bool VolumeUndefined;public double Volume{get{if(VolumeUndefined)throw new InvalidOperationException("open shell volume undefined");return StoredVolume;}set{StoredVolume=value;}}public BoundingBoxXYZ Box;public List<string> Shapes=new List<string>();public bool Disposed;
        public BoundingBoxXYZ GetBoundingBox()=>Box;
        public void Dispose(){Disposed=true;}
    }
    public static class SolidUtils
    {
        public static Solid CreateTransformed(Solid source,Transform transform)
        {
            var points=new List<XYZ>();var b=source.Box;
            for(int i=0;i<8;i++)points.Add(transform.OfPoint(b.Transform.OfPoint(new XYZ((i&1)==0?b.Min.X:b.Max.X,(i&2)==0?b.Min.Y:b.Max.Y,(i&4)==0?b.Min.Z:b.Max.Z))));
            return new Solid{Faces=new FaceCount{Size=source.Faces.Size},StoredVolume=source.StoredVolume,VolumeUndefined=source.VolumeUndefined,Shapes=source.Shapes.ToList(),Box=new BoundingBoxXYZ{Min=new XYZ(points.Min(p=>p.X),points.Min(p=>p.Y),points.Min(p=>p.Z)),Max=new XYZ(points.Max(p=>p.X),points.Max(p=>p.Y),points.Max(p=>p.Z))}};
        }
    }
    public enum BooleanOperationsType{Union}
    public static class BooleanOperationsUtils
    {
        public static int Calls;public static bool Fail;public static Exception Failure;public static Solid First,Second;
        public static Solid ExecuteBooleanOperation(Solid a,Solid b,BooleanOperationsType operation)
        {
            Calls++;First=a;Second=b;if(Failure!=null)throw Failure;if(Fail)throw new InvalidOperationException("native union failed");
            return new Solid{Volume=a.Volume+b.Volume,Shapes=a.Shapes.Concat(b.Shapes).ToList(),Box=new BoundingBoxXYZ{Min=new XYZ(Math.Min(a.Box.Min.X,b.Box.Min.X),Math.Min(a.Box.Min.Y,b.Box.Min.Y),Math.Min(a.Box.Min.Z,b.Box.Min.Z)),Max=new XYZ(Math.Max(a.Box.Max.X,b.Box.Max.X),Math.Max(a.Box.Max.Y,b.Box.Max.Y),Math.Max(a.Box.Max.Z,b.Box.Max.Z))}};
        }
    }
    public class ElementId
    {
        public int Value;public ElementId(int value){Value=value;}
        public static readonly ElementId InvalidElementId=new ElementId(-1);
        public override bool Equals(object o)=>(o as ElementId)?.Value==Value;public override int GetHashCode()=>Value;
        public override string ToString()=>Value.ToString();
    }
    public enum CategoryType{Model,Annotation}
    public class Category{public CategoryType CategoryType=CategoryType.Model;}
    public enum ViewDetailLevel{Fine}
    public class Element
    {
        public ElementId Id=new ElementId(0);public Category Category=new Category();public bool ViewSpecific;public GeometryElement Geometry;
        public Options UsedOptions;public GeometryElement get_Geometry(Options options){UsedOptions=options;return Geometry;}
    }
    public class ElementType:Element{}
    public class RevitLinkInstance:Element{}
    public class ImportInstance:Element{}
    public class Options:IDisposable{public ViewDetailLevel DetailLevel;public bool IncludeNonVisibleObjects;public void Dispose(){}}
    public enum BuiltInCategory{OST_StructuralFoundation=1,OST_Mass=3,OST_Roofs=4}
    public enum TemporaryViewMode{TemporaryHideIsolate,TemporaryViewProperties}
    public enum BuiltInParameter{VIS_GRAPHICS_MODEL=2}
    public enum MassDisplayTemporaryOverrideType{ShowMassByViewSettings,ShowMassFormAndFloors}
    public class View:Element
    {
        public bool CanTemporary=true,FailIsolation,TemporaryProperties;
        public List<ElementId> Isolated=new List<ElementId>();public List<TemporaryViewMode> DisabledModes=new List<TemporaryViewMode>();
        public bool CanUseTemporaryVisibilityModes()=>CanTemporary;
        public bool IsTemporaryHideIsolateActive()=>Temporary;
        public void DisableTemporaryViewMode(TemporaryViewMode mode){DisabledModes.Add(mode);if(mode==TemporaryViewMode.TemporaryHideIsolate){Temporary=false;Isolated.Clear();}}
        public void IsolateCategoriesTemporary(ICollection<ElementId> ids){if(FailIsolation)return;Isolated=ids.ToList();Temporary=true;}
        public ElementId ViewTemplateId=ElementId.InvalidElementId;public bool Hidden,Temporary,CanHide=true;public int Changes;
        public List<ElementId> Controlled=new List<ElementId>(),NonControlled=new List<ElementId>();
        public bool CanCategoryBeHidden(ElementId id)=>CanHide;public bool GetCategoryHidden(ElementId id)=>Hidden;
        public void SetCategoryHidden(ElementId id,bool value){Hidden=value;Changes++;}public void HideCategoryTemporary(ElementId id){Temporary=true;Changes++;}
        public ICollection<ElementId> GetTemplateParameterIds()=>Controlled;public ICollection<ElementId> GetNonControlledTemplateParameterIds()=>NonControlled;
    }
    public class Document
    {
        public View ActiveView=new View();public Dictionary<int,Element> Elements=new Dictionary<int,Element>();
        public Element GetElement(ElementId id)=>Elements.ContainsKey(id.Value)?Elements[id.Value]:null;
        public MassDisplayTemporaryOverrideType MassDisplayTemporaryOverride{get;set;}
    }
    public enum TransactionStatus{Started,Committed,RolledBack}
    public class Transaction:IDisposable
    {
        private TransactionStatus status;public Transaction(Document doc,string name){}public void Start(){status=TransactionStatus.Started;}
        public TransactionStatus Commit()=>status=TransactionStatus.Committed;public TransactionStatus GetStatus()=>status;public void RollBack(){status=TransactionStatus.RolledBack;}public void Dispose(){}
    }
    public class SubTransaction:Transaction{public SubTransaction(Document doc):base(doc,""){} }
}
namespace Autodesk.Revit.Exceptions{public class RegenerationFailedException:Exception{} public class InvalidOperationException:Exception{public InvalidOperationException(string message):base(message){}}}
namespace ARV.Common
{
    public static class ElementIds{public static ElementId Create(BuiltInCategory c)=>new ElementId((int)c);public static ElementId Create(BuiltInParameter p)=>new ElementId((int)p);}
    public static class RevitSupport{public static void Commit(Transaction t){if(t.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException();}}
}
class WaterproofingTests
{
    static int checks;
    static void Check(bool value,string label){if(!value)throw new Exception(label);checks++;}
    static bool Point(XYZ p,double x,double y,double z)=>Math.Abs(p.X-x)+Math.Abs(p.Y-y)+Math.Abs(p.Z-z)<1e-8;
    static Solid Body(string shape,double x,double y,double z,double size=2)=>new Solid{Volume=size*size*size,Shapes=new List<string>{shape},Box=new BoundingBoxXYZ{Min=new XYZ(x,y,z),Max=new XYZ(x+size,y+size,z+size)}};
    static Element Source(int id,params GeometryObject[] items)=>new Element{Id=new ElementId(id),Geometry=new GeometryElement(items)};
    static void Main()
    {
        var warnings=new List<string>();var original=Body("full slab with hole and curved faces",100,200,30);var slab=Source(1,original);
        using(var result=WaterproofingUnion.Build(new[]{slab},warnings))
        {
            Check(Point(result.Origin,100,200,30),"bbox minimum matches Dynamo insertion point");
            Check(Point(result.Body.Box.Min,0,0,0)&&Point(result.Body.Box.Max,2,2,2),"source size preserved without 0.3048 rescaling");
            Check(result.Body.Shapes.Single()==original.Shapes.Single(),"full original body retained without face reconstruction");
            Check(result.SolidCount==1&&BooleanOperationsUtils.Calls==0,"single solid copied without union/extrusion");
        }
        Check(!original.Disposed&&Point(original.Box.Min,100,200,30),"source model geometry not modified or disposed");
        Check(!slab.UsedOptions.IncludeNonVisibleObjects,"invisible construction geometry excluded");
        var rotate=new Transform{X=new XYZ(0,1,0),Y=new XYZ(-1,0,0),Origin=new XYZ(10,20,30)};
        var nested=Source(2,new GeometryInstance{Transform=rotate,Geometry=new GeometryElement{new GeometryInstance{Transform=Transform.CreateTranslation(new XYZ(4,5,6)),Geometry=new GeometryElement{Body("pit solid",0,0,0)}}}});
        using(var result=WaterproofingUnion.Build(new[]{nested},warnings))Check(Point(result.Origin,3,24,36),"nested source placement applied once");
        using(var result=WaterproofingUnion.Build(new[]{Source(3,new GeometryInstance{Transform=new Transform{X=new XYZ(-1,0,0),Origin=new XYZ(10,0,0)},Geometry=new GeometryElement{Body("mirrored source",0,0,0)}})},warnings))Check(Point(result.Origin,8,0,0),"mirrored source placement");
        using(var result=WaterproofingUnion.Build(new[]{slab,nested},warnings))
        {
            Check(result.SolidCount==2&&result.Body.Shapes.Count==2,"all whole solids passed to union");
            Check(BooleanOperationsUtils.Calls==1,"one native union for two solids");
            Check(Point(result.Origin,3,24,30),"common insertion point from all source bounds");
        }
        using(var result=WaterproofingUnion.Build(new[]{slab,slab},warnings))Check(result.SolidCount==1,"repeated element selected once");
        var empty=Source(4,new Solid{Volume=0});warnings.Clear();using(var result=WaterproofingUnion.Build(new[]{slab,empty},warnings))Check(result.SolidCount==1&&warnings.Count==1,"zero-volume entries filtered with report");
        try{WaterproofingUnion.Build(new[]{empty},warnings);Check(false,"empty geometry must fail");}catch(InvalidOperationException){checks++;}
        BooleanOperationsUtils.Fail=true;try{try{WaterproofingUnion.Build(new[]{slab,nested},warnings);Check(false,"union error must propagate");}catch(InvalidOperationException){checks++;}}finally{BooleanOperationsUtils.Fail=false;}
        var nativeFailure=new Autodesk.Revit.Exceptions.InvalidOperationException("native Boolean failed");
        BooleanOperationsUtils.Failure=nativeFailure;
        try
        {
            try{WaterproofingUnion.Build(new[]{slab,nested},warnings);Check(false,"native failure must not succeed");}
            catch(InvalidOperationException ex)
            {
                Check(ReferenceEquals(ex.InnerException,nativeFailure),"Revit exception retained as cause");
                Check(ex.Message.Contains("2 из 2")&&ex.Message.Contains("native Boolean failed"),"source union stage and original error retained");
                Check(BooleanOperationsUtils.First.Disposed&&BooleanOperationsUtils.Second.Disposed,"failed source union releases temporary solids");
                Check(!original.Disposed,"failed union does not dispose model geometry");
            }
            try{WaterproofingUnion.Unite(original,original,"Lower shell segment 7 of 24");Check(false,"shell failure must not succeed");}
            catch(InvalidOperationException ex){Check(ex.Message.StartsWith("Lower shell segment 7 of 24")&&ReferenceEquals(ex.InnerException,nativeFailure),"shell stage retained for exporter");}
            var regeneration=new Autodesk.Revit.Exceptions.RegenerationFailedException();BooleanOperationsUtils.Failure=regeneration;
            try{WaterproofingUnion.Unite(original,original,"stage");Check(false,"regeneration failure must propagate");}
            catch(Autodesk.Revit.Exceptions.RegenerationFailedException ex){Check(ReferenceEquals(ex,regeneration),"regeneration failure is never wrapped as recoverable geometry failure");}
        }
        finally{BooleanOperationsUtils.Failure=null;}
        Check(WaterproofingUnion.CanSelect(slab)&&!WaterproofingUnion.CanSelect(new RevitLinkInstance())&&!WaterproofingUnion.CanSelect(new ImportInstance()),"source model selection");
        Check(!WaterproofingUnion.CanSelect(new ElementType())&&!WaterproofingUnion.CanSelect(new Element{ViewSpecific=true}),"non-model objects excluded");
        var sheet=Body("open lower shell",0,0,0);sheet.Volume=0;sheet.Faces.Size=4;var sheetSource=Source(11,sheet);
        var captured=new List<Solid>();WaterproofingUnion.Collect(sheetSource.Geometry,Transform.Identity,captured,true);
        Check(captured.Count==1&&captured[0].Faces.Size==4,"diagnostic capture retains zero-volume open shell");
        captured.Clear();WaterproofingUnion.Collect(sheetSource.Geometry,Transform.Identity,captured);
        Check(captured.Count==0,"ordinary source union still excludes zero-volume geometry");
        sheet.VolumeUndefined=true;captured.Clear();WaterproofingUnion.Collect(sheetSource.Geometry,Transform.Identity,captured,true);
        Check(captured.Count==1,"open shell capture never requests an undefined volume");
        var doc=new Document();var other=new View();doc.Elements[50]=other;warnings.Clear();WaterproofingView.Prepare(doc,warnings);
        Check(doc.ActiveView.Temporary&&!other.Temporary&&other.Changes==0,"isolation is local to current view");
        Check(!doc.ActiveView.Hidden&&doc.ActiveView.Changes==0,"persistent category settings unchanged");
        Check(doc.ActiveView.Isolated.Select(i=>i.Value).OrderBy(i=>i).SequenceEqual(new[]{3,4}),"category mask contains only mass and roofs, including future roofs");
        Check(doc.MassDisplayTemporaryOverride==MassDisplayTemporaryOverrideType.ShowMassFormAndFloors,"native mass display retained");
        var template=new View();template.Controlled.Add(new ElementId(2));doc.Elements[10]=template;doc.ActiveView=new View{ViewTemplateId=new ElementId(10),Temporary=true,TemporaryProperties=true};
        doc.ActiveView.Isolated.Add(new ElementId(1));WaterproofingView.Prepare(doc,warnings);
        Check(template.Changes==0&&doc.ActiveView.Changes==0,"view template and persistent categories not modified");
        Check(doc.ActiveView.DisabledModes.SequenceEqual(new[]{TemporaryViewMode.TemporaryHideIsolate}),"only previous hide/isolate mode reset");
        Check(doc.ActiveView.TemporaryProperties&&doc.ActiveView.Isolated.All(id=>id.Value!=1),"other temporary modes retained and previous isolation replaced");
        doc.ActiveView.Hidden=true;WaterproofingView.Prepare(doc,warnings);Check(doc.ActiveView.Hidden&&doc.ActiveView.Changes==0,"pre-existing manual category hiding retained");
        doc.ActiveView.CanTemporary=false;try{WaterproofingView.Prepare(doc,warnings);Check(false,"unsupported view must report refusal");}catch(InvalidOperationException){checks++;}
        doc.ActiveView.CanTemporary=true;doc.ActiveView.Temporary=false;doc.ActiveView.FailIsolation=true;try{WaterproofingView.Prepare(doc,warnings);Check(false,"failed isolation must not report success");}catch(InvalidOperationException){checks++;}
        Console.WriteLine("PASS: "+checks+" original-solid extraction, union flow, placement and view-state checks on API doubles. No native geometry execution.");
    }
}
