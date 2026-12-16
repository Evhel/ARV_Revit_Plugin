// Ограниченные двойники API: проверяют наш адаптер геометрии без запуска Revit.
// Пересечения вычисляются независимо, методом отсечения отрезка параллелепипедом.
using System;
using System.Collections.Generic;
using System.Linq;
namespace Autodesk.Revit.DB
{
    public class ApiObject : IDisposable { public void Dispose() {} }
    public class ElementId { public int IntegerValue; public ElementId(int value) { IntegerValue=value; } public static readonly ElementId InvalidElementId=new ElementId(-1); }
    public enum BuiltInParameter { WALL_BASE_OFFSET, WALL_HEIGHT_TYPE, WALL_TOP_OFFSET, WALL_USER_HEIGHT_PARAM }
    public class Parameter
    {
        public double Number; public ElementId Id=new ElementId(100); public bool IsShared; public Guid GUID;
        public Definition Definition=new Definition(); public StorageType StorageType=StorageType.String; public string Value;
        public bool HasValue => Value!=null; public string AsString()=>Value; public string AsValueString()=>Value;
        public double AsDouble() => Number; public ElementId AsElementId() => Id;
    }
    public class Definition { public string Name="Parameter"; }
    public enum StorageType { None,String,Double,Integer,ElementId }
    public class Category { public ElementId Id=new ElementId(1);public string Name="Category";public Material Material; }
    public class ParameterBag : IEnumerable<Parameter>
    {
        private readonly Dictionary<BuiltInParameter,Parameter> builtin=new Dictionary<BuiltInParameter,Parameter>();
        private readonly List<Parameter> custom=new List<Parameter>();
        public Parameter this[BuiltInParameter key] { get=>builtin[key];set=>builtin[key]=value; }
        public bool ContainsKey(BuiltInParameter key)=>builtin.ContainsKey(key);
        public bool Remove(BuiltInParameter key)=>builtin.Remove(key);
        public void Add(Parameter p)=>custom.Add(p);
        public IEnumerator<Parameter> GetEnumerator()=>builtin.Values.Concat(custom).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    }
    public class Document
    {
        public View ActiveView;
        public readonly Dictionary<int,Element> Elements=new Dictionary<int,Element>();
        public Element GetElement(string uid)=>Elements.Values.SingleOrDefault(e=>e.UniqueId==uid);
        public Element GetElement(ElementId id) => id != null && Elements.ContainsKey(id.IntegerValue) ? Elements[id.IntegerValue] : null;
    }
    public class Element
    {
        public Document Document; public string StableUid; public string UniqueId=>StableUid ?? "id:"+Id.IntegerValue; public string Name="Test"; public ElementId Id=new ElementId(1), TypeId=new ElementId(10), LevelId=new ElementId(11);
        public Category Category=new Category(); public int GuidReads;
        public Location Location; public GeometryElement Geometry;public bool FailGeometry;public int GeometryReads;
        private readonly Dictionary<Guid,Autodesk.Revit.DB.ExtensibleStorage.Entity> entities=new Dictionary<Guid,Autodesk.Revit.DB.ExtensibleStorage.Entity>();
        public Autodesk.Revit.DB.ExtensibleStorage.Entity GetEntity(Autodesk.Revit.DB.ExtensibleStorage.Schema schema)=>entities.ContainsKey(schema.Id)?entities[schema.Id]:new Autodesk.Revit.DB.ExtensibleStorage.Entity();
        public void SetEntity(Autodesk.Revit.DB.ExtensibleStorage.Entity entity){entities[entity.Schema.Id]=entity;}
        public bool DeleteEntity(Autodesk.Revit.DB.ExtensibleStorage.Schema schema)=>entities.Remove(schema.Id);
        public Parameter get_Parameter(Guid guid) { GuidReads++;return Parameters.FirstOrDefault(p=>p.IsShared && p.GUID==guid); }
        public BoundingBoxXYZ get_BoundingBox(object view)
        {var solid=Geometry.OfType<Solid>().First();return new BoundingBoxXYZ{Min=solid.Min,Max=solid.Max};}
        public ElementId GetTypeId() => TypeId; public GeometryElement get_Geometry(Options options) {GeometryReads++;if(FailGeometry)throw new Autodesk.Revit.Exceptions.InvalidOperationException();return Geometry;}
        public readonly ParameterBag Parameters=new ParameterBag();
        public Parameter get_Parameter(BuiltInParameter key) => Parameters.ContainsKey(key) ? Parameters[key] : null;
    }
    public class RevitLinkInstance : Element { public Document LinkedDocument; public Transform Pose=Transform.Identity; public Document GetLinkDocument()=>LinkedDocument; public Transform GetTotalTransform()=>Pose; }
    public class Group : Element { public readonly List<ElementId> Members=new List<ElementId>();public IList<ElementId> GetMemberIds()=>Members; }
    public class CurveElement : Element { public Curve GeometryCurve; }
    public class DataStorage : Element
    {
        public static DataStorage Create(Document doc){int id=doc.Elements.Keys.DefaultIfEmpty(0).Max()+1;var store=new DataStorage{Id=new ElementId(id),Document=doc};doc.Elements[id]=store;return store;}
    }
    public class Material : Element {}
    public class FilteredElementCollector : IEnumerable<Element>
    {
        private IEnumerable<Element> elements;
        public FilteredElementCollector(Document doc){elements=doc.Elements.Values;}
        public FilteredElementCollector OfClass(Type type){elements=elements.Where(e=>type.IsInstanceOfType(e));return this;}
        public IEnumerator<Element> GetEnumerator()=>elements.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    }
    public class View { public XYZ Origin=new XYZ(0,0,0); public XYZ RightDirection=new XYZ(1,0,0),UpDirection=new XYZ(0,0,1),ViewDirection=new XYZ(0,1,0); }
    public class Transform
    {
        public static Transform Identity=>new Transform();
        public XYZ BasisX=new XYZ(1,0,0),BasisY=new XYZ(0,1,0),BasisZ=new XYZ(0,0,1),Origin=new XYZ(0,0,0);
        public XYZ OfVector(XYZ p)=>BasisX*p.X+BasisY*p.Y+BasisZ*p.Z;
        public XYZ OfPoint(XYZ p)=>Origin+OfVector(p);
        public Transform Inverse
        {
            get
            {
                double det=BasisX.DotProduct(BasisY.CrossProduct(BasisZ));
                var x=BasisY.CrossProduct(BasisZ)*(1/det);var y=BasisZ.CrossProduct(BasisX)*(1/det);var z=BasisX.CrossProduct(BasisY)*(1/det);
                var inverse=new Transform{BasisX=new XYZ(x.X,y.X,z.X),BasisY=new XYZ(x.Y,y.Y,z.Y),BasisZ=new XYZ(x.Z,y.Z,z.Z)};
                inverse.Origin=inverse.OfVector(Origin)*-1;return inverse;
            }
        }
        public Transform Multiply(Transform other)=>new Transform{BasisX=OfVector(other.BasisX),BasisY=OfVector(other.BasisY),BasisZ=OfVector(other.BasisZ),Origin=OfPoint(other.Origin)};
    }
    public class FamilyInstance : Element
    {
        public GeometryElement OriginalGeometry;public Transform Pose=Transform.Identity;public int OriginalReads,RenderReads;
        public GeometryElement GetOriginalGeometry(Options options)
        {
            if(options.ComputeReferences || options.View!=null)throw new ArgumentException("OriginalGeometry must not request references or view-specific representation");
            OriginalReads++;return OriginalGeometry;
        }
        public Transform GetTransform()=>Pose;
        public new GeometryElement get_Geometry(Options options){RenderReads++;return Geometry;}
    }
    public class BoundingBoxXYZ { public XYZ Min,Max;public Transform Transform=new Transform(); }
    public class HostObject : Element
    {
        public XYZ TopNormal=new XYZ(0,0,1);public Exception FaceFailure;
        public List<Reference> TopFaces=new List<Reference>(),BottomFaces=new List<Reference>();
        public object GetGeometryObjectFromReference(Reference r) {if(FaceFailure!=null)throw FaceFailure;return r.Face ?? new PlanarFace{FaceNormal=TopNormal};}
    }
    public class Wall : HostObject { public WallType WallType=new WallType(); public XYZ Orientation=new XYZ(1,0,0); }
    public class Floor : HostObject {} public class Ceiling : HostObject {} public class RoofBase : HostObject {}
    public class Level : Element { public double ProjectElevation; }
    public class HostObjAttributes : Element { public CompoundStructure Structure; public CompoundStructure GetCompoundStructure() => Structure; }
    public class WallType : HostObjAttributes { public WallKind Kind=WallKind.Basic; }
    public enum WallKind { Basic, Curtain } public enum MaterialFunctionAssignment { Structure, StructuralDeck }
    public class CompoundStructureLayer { public double Width; public int Material; public ElementId MaterialId=>new ElementId(Material); public MaterialFunctionAssignment Function; }
    public class CompoundStructure : ApiObject
    {
        public int VariableLayerIndex=-1; public bool IsVerticallyCompound; public List<CompoundStructureLayer> Layers=new List<CompoundStructureLayer>();
        public int LayerCount => Layers.Count; public double Width;
        public double SampledHeight,SampledOffset; public int SampleCount;
        public Func<double,double,CompoundStructure> AtHeight;
        public List<CompoundStructureLayer> GetLayers() => Layers;
        public double GetWidth() => Width;
        public CompoundStructure GetSimpleCompoundStructure(double height,double offset)
        { SampleCount++;SampledHeight=height;SampledOffset=offset;return AtHeight(height,offset); }
    }
    public class XYZ
    {
        public double X,Y,Z; public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
        public static XYZ operator +(XYZ a,XYZ b) => new XYZ(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static XYZ operator -(XYZ a,XYZ b) => new XYZ(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static XYZ operator *(XYZ a,double b) => new XYZ(a.X*b,a.Y*b,a.Z*b);
        public double DotProduct(XYZ b) => X*b.X+Y*b.Y+Z*b.Z;
        public XYZ CrossProduct(XYZ b)=>new XYZ(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
        public double GetLength()=>Math.Sqrt(DotProduct(this));
        public double DistanceTo(XYZ b) { var d=this-b; return Math.Sqrt(d.DotProduct(d)); }
        public XYZ Normalize() { double length=Math.Sqrt(DotProduct(this));return this*(1/length); }
    }
    public class GeometryObject : ApiObject {}
    public class Curve : GeometryObject { public XYZ A,B; public XYZ GetEndPoint(int i) => i==0 ? A : B; }
    public class Line : Curve { public static Line CreateBound(XYZ a,XYZ b) => new Line{A=a,B=b}; }
    public class Location {} public class LocationCurve : Location { public Curve Curve; }
    public class GeometryElement : List<GeometryObject>, IDisposable { public void Dispose() {} }
    public class GeometryInstance : GeometryObject
    {
        public GeometryElement Geometry;public Transform Transform=Transform.Identity;
        public GeometryElement GetInstanceGeometry()=>Geometry;public GeometryElement GetSymbolGeometry()=>Geometry;
    }
    public class PolyLine : GeometryObject { public IList<XYZ> Points;public IList<XYZ> GetCoordinates()=>Points; }
    public class Edge { public Curve Curve;public Curve AsCurve()=>Curve; }
    public class FaceArray { public int Size=6; }
    public class Solid : GeometryObject
    {
        public XYZ Min,Max; public FaceArray Faces=new FaceArray(); public double Volume=1;public List<Edge> Edges=new List<Edge>();
        // Независимое отсечение выпуклого тела полупространствами n*p <= offset.
        public List<Tuple<XYZ,double>> ClipPlanes=new List<Tuple<XYZ,double>>();
        public SolidCurveIntersection IntersectWithCurve(Line line,SolidCurveIntersectionOptions options)
        {
            double from=0,to=1;var a=line.A;var d=line.B-line.A;
            double[] origin={a.X,a.Y,a.Z},delta={d.X,d.Y,d.Z},low={Min.X,Min.Y,Min.Z},high={Max.X,Max.Y,Max.Z};
            for(int i=0;i<3;i++)
            {
                if(Math.Abs(delta[i])<1e-12) { if(origin[i]<low[i] || origin[i]>high[i])return new SolidCurveIntersection();continue; }
                double enter=(low[i]-origin[i])/delta[i],exit=(high[i]-origin[i])/delta[i];
                from=Math.Max(from,Math.Min(enter,exit));to=Math.Min(to,Math.Max(enter,exit));
                if(from>=to)return new SolidCurveIntersection();
            }
            foreach(var plane in ClipPlanes)
            {
                double value=plane.Item1.DotProduct(a)-plane.Item2,rate=plane.Item1.DotProduct(d);
                if(Math.Abs(rate)<1e-12){if(value>0)return new SolidCurveIntersection();continue;}
                double t=-value/rate;if(rate>0)to=Math.Min(to,t);else from=Math.Max(from,t);
                if(from>=to)return new SolidCurveIntersection();
            }
            return new SolidCurveIntersection { Segment=Line.CreateBound(a+d*from,a+d*to) };
        }
    }
    public class SolidCurveIntersectionOptions : ApiObject {}
    public class SolidCurveIntersection : ApiObject { public Curve Segment; public int SegmentCount => Segment==null ? 0:1; public Curve GetCurveSegment(int i) => Segment; }
    public class Options : ApiObject { public ViewDetailLevel DetailLevel; public bool IncludeNonVisibleObjects,ComputeReferences;public View View; }
    public enum ViewDetailLevel { Fine }
    public class Reference { public ElementId ElementId; public ElementId LinkedElementId=ElementId.InvalidElementId; public Face Face; }
    public class Face
    {
        public XYZ FaceNormal,Origin=new XYZ(0,0,0); public List<XYZ> Vertices=new List<XYZ>();
        public Mesh Triangulate()=>new Mesh{Vertices=Vertices};
        public Mesh Triangulate(double detail)=>new Mesh{Vertices=Vertices};
    }
    public class PlanarFace : Face {}
    public class Mesh : GeometryObject
    {
        public IList<XYZ> Vertices;public List<XYZ[]> Triangles=new List<XYZ[]>();public int NumTriangles=>Triangles.Count;
        public MeshTriangle get_Triangle(int i)=>new MeshTriangle{Points=Triangles[i]};
    }
    public class MeshTriangle { public XYZ[] Points;public XYZ get_Vertex(int i)=>Points[i]; }
    public static class HostObjectUtils
    {
        public static IList<Reference> GetTopFaces(HostObject host) => host.TopFaces.Count>0 ? (IList<Reference>)host.TopFaces : new[]{new Reference()};
        public static IList<Reference> GetBottomFaces(HostObject host) => host.BottomFaces;
    }
    public class UnitTypeId { public static readonly UnitTypeId Millimeters=new UnitTypeId(); }
    public static class UnitUtils { public static double ConvertToInternalUnits(double value,UnitTypeId id) => value/304.8; public static double ConvertFromInternalUnits(double value,UnitTypeId id) => value*304.8; }
}
namespace ARV.Common
{
    public static class Algorithms { public static readonly StringComparer NameComparer=StringComparer.OrdinalIgnoreCase; }
    public static class RevitSupport { public static string Text(Autodesk.Revit.DB.Parameter p)=>p.AsString(); }
}
namespace Autodesk.Revit.UI
{
    public enum TaskDialogResult { Cancel,CommandLink1,CommandLink2,CommandLink3 }
    public enum TaskDialogCommandLinkId { CommandLink1,CommandLink2,CommandLink3 }
    public enum TaskDialogCommonButtons { Cancel }
    public class TaskDialog
    {
        public static readonly Queue<TaskDialogResult> Answers=new Queue<TaskDialogResult>();
        public string MainInstruction,MainContent;public TaskDialogCommonButtons CommonButtons;private bool canFinish;
        public TaskDialog(string title){}public void AddCommandLink(TaskDialogCommandLinkId id,string text){if(id==TaskDialogCommandLinkId.CommandLink3)canFinish=true;}
        public TaskDialogResult Show()=>Answers.Count>0?Answers.Dequeue():canFinish?TaskDialogResult.CommandLink3:TaskDialogResult.CommandLink1;
    }
    public class UIDocument { private Autodesk.Revit.DB.Document document; public Autodesk.Revit.DB.Document Document {get=>document;set{document=value;Selection.Document=value;}} public Selection.Selection Selection=new Selection.Selection(); }
}
namespace Autodesk.Revit.UI.Selection
{
    using Autodesk.Revit.DB;
    public interface ISelectionFilter { bool AllowElement(Element e);bool AllowReference(Reference r,XYZ p); }
    public enum ObjectType { Element,PointOnElement,LinkedElement }
    public class Selection
    {
        public Document Document; public int Cleared,FirstPicks,MultiPicks; public Reference First; public IList<Reference> Multiple;
        public IList<Reference> Initial; public ISelectionFilter LastFilter;
        public ICollection<ElementId> GetElementIds(){throw new Exception("Preselection must never be read");}
        public void SetElementIds(ICollection<ElementId> ids){if(ids.Count!=0)throw new Exception("Expected clear selection");Cleared++;}
        private readonly Queue<Reference> picks=new Queue<Reference>();
        public void SetPicks(params Reference[] references){picks.Clear();foreach(var r in references)picks.Enqueue(r);}
        public void SetBatches(params IList<Reference>[] batches){Batches.Clear();foreach(var batch in batches)Batches.Enqueue(batch);}
        private IList<Reference> Batch()
        {var batch=Batches.Count>0?Batches.Dequeue():Multiple;if(batch==null)throw new Autodesk.Revit.Exceptions.OperationCanceledException();return batch;}
        public ObjectType LastObjectType; public readonly List<ObjectType> PickTypes=new List<ObjectType>(); public readonly Queue<IList<Reference>> Batches=new Queue<IList<Reference>>();
        public Reference PickObject(ObjectType type,ISelectionFilter filter,string prompt)
        {
            FirstPicks++;LastObjectType=type;LastFilter=filter;PickTypes.Add(type);
            if(picks.Count==0)throw new Autodesk.Revit.Exceptions.OperationCanceledException();
            var picked=picks.Dequeue();if(picked==null)throw new Autodesk.Revit.Exceptions.OperationCanceledException();if(!(type==ObjectType.Element ? filter.AllowElement(Document.GetElement(picked.ElementId)) : filter.AllowReference(picked,new XYZ(0,0,0))))throw new Exception("Test supplied a filtered reference");return picked;
        }
        public IList<Reference> PickObjects(ObjectType type,ISelectionFilter filter,string prompt)
        {MultiPicks++;LastFilter=filter;LastObjectType=type;PickTypes.Add(type);Initial=null;return Batch();}
        public IList<Reference> PickObjects(ObjectType type,ISelectionFilter filter,string prompt,IList<Reference> initial)
        {if(type==ObjectType.PointOnElement)throw new InvalidOperationException("API 2022 disallows preselected PointOnElement");MultiPicks++;LastFilter=filter;LastObjectType=type;PickTypes.Add(type);Initial=initial;return Batch();}
    }
}

namespace ARV.LayerFlag { internal static class FlagCutVisibility { internal static System.Func<Autodesk.Revit.DB.Element,Autodesk.Revit.DB.View,bool> Test=(e,v)=>true; internal static bool IsCut(Autodesk.Revit.DB.Element element,Autodesk.Revit.DB.View view){return Test(element,view);} } }
