using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.Serialization.Json;
using Autodesk.Revit.DB;
using ARV.Productivity;
namespace Autodesk.Revit.Exceptions {public class RegenerationFailedException:Exception{}}
namespace Autodesk.Revit.DB
{
    public class XYZ
    {
        public double X,Y,Z;public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
        public static XYZ Zero=>new XYZ(0,0,0);
        public static XYZ operator +(XYZ a,XYZ b)=>new XYZ(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static XYZ operator /(XYZ a,double s)=>new XYZ(a.X/s,a.Y/s,a.Z/s);
    }
    public class UV{public XYZ Position;}
    public class Transform{public XYZ Shift=XYZ.Zero;public static Transform Identity=>new Transform();public static Transform CreateTranslation(XYZ shift)=>new Transform{Shift=shift};}
    public class IntersectionResult:IDisposable{public UV UVPoint;public XYZ XYZPoint;public void Dispose(){}}
    public class Curve{public IList<XYZ> Points;public IList<XYZ> Tessellate()=>Points;}
    public class MeshTriangle{public XYZ[] Points;public XYZ get_Vertex(int i)=>Points[i];}
    public class Mesh:IDisposable{public XYZ[] Points;public int NumTriangles=>1;public MeshTriangle get_Triangle(int i)=>new MeshTriangle{Points=Points};public void Dispose(){}}
    public class Face
    {
        public XYZ Shift=XYZ.Zero;public bool FailProjection;public double Area=>2;
        public IList<IList<Curve>> GetEdgesAsCurveLoops()=>new List<IList<Curve>>{new List<Curve>{new Curve{Points=new[]{Shift,Shift+new XYZ(1,0,0),Shift+new XYZ(0,1,0),Shift}}}};
        public Mesh Triangulate()=>new Mesh{Points=new[]{Shift,Shift+new XYZ(1,0,0),Shift+new XYZ(0,1,0)}};
        public IntersectionResult Project(XYZ p)=>FailProjection?null:new IntersectionResult{UVPoint=new UV{Position=p},XYZPoint=p};
        public XYZ ComputeNormal(UV p)=>new XYZ(0,0,-1);
    }
    public class RuledFace:Face{}
    public class PlanarFace:Face{public XYZ Origin=>Shift;public XYZ FaceNormal=>new XYZ(0,0,-1);}
    public class Solid:IDisposable
    {
        public List<Face> Faces=new List<Face>();public double Volume{get{if(Sheet)throw new Exception("Sheet volume must not be queried");return 10;}}
        public bool Sheet,Disposed;public void Dispose(){Disposed=true;}
    }
    public static class SolidUtils
    {
        public static Solid LastCopy;
        public static Solid CreateTransformed(Solid source,Transform transform)
        {
            var copy=new Solid{Sheet=source.Sheet};
            foreach(var face in source.Faces)
            {
                Face clone=face is PlanarFace?(Face)new PlanarFace():new RuledFace();
                clone.Shift=face.Shift+transform.Shift;clone.FailProjection=face.FailProjection;copy.Faces.Add(clone);
            }
            LastCopy=copy;return copy;
        }
    }
    public enum ViewDetailLevel{Fine}
    public class Options:IDisposable{public ViewDetailLevel DetailLevel;public bool IncludeNonVisibleObjects;public void Dispose(){}}
    public class Category{public string Name="foundation";}
    public class Element{public int Id;public Category Category=new Category();public List<Solid> Geometry=new List<Solid>();public List<Solid> get_Geometry(Options options)=>Geometry;}
}
namespace ARV.Productivity
{
    internal static class WaterproofingUnion
    {
        internal static void Collect(List<Solid> geometry,Transform transform,IList<Solid> output,bool sheets)
        {foreach(var solid in geometry)if(!solid.Sheet||sheets)output.Add(SolidUtils.CreateTransformed(solid,transform));}
    }
}
class WaterproofingDiagnosticTests
{
    static int checks;
    static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
    static GeometryCapture Read(string path){using(var f=File.OpenRead(path))return (GeometryCapture)new DataContractJsonSerializer(typeof(GeometryCapture)).ReadObject(f);}
    static void Main(string[] args)
    {
        var path=Path.Combine(args[0],"diagnostic-fixture.json");
        var body=new Solid{Faces=new List<Face>{new PlanarFace(),new RuledFace()}};
        var source=new Element{Id=17,Geometry=new List<Solid>{body}};
        WaterproofingDiagnostics.Save(path,new[]{source},null,body,new XYZ(100,200,300),"RuledFace failure");
        var data=Read(path);Check(data.Solids.Count==2,"source and union without result");Check(data.Failure=="RuledFace failure","failure serialized");
        var union=data.Solids.Single(s=>s.Role=="union");Check(union.Faces[1].Kind=="RuledFace","native face kind");
        Check(union.Faces[0].Origin.SequenceEqual(new double[]{100,200,300}),"union restored to project coordinates");
        Check(union.Faces[1].Triangles[0][0].SequenceEqual(new double[]{100,200,300}),"triangles translated");
        Check(union.Faces[1].NormalSamples.Count==1&&union.Faces[1].NormalSamples[0][1][2]==-1,"actual normal exported");
        Check(union.Faces[1].NormalSamples[0][0][2]==300,"normal sample in project coordinates");
        Check(data.Solids[0].Faces[0].Origin[0]==0&&body.Faces[0].Shift.X==0&&!body.Disposed,"source and original union unchanged");
        Check(SolidUtils.LastCopy.Disposed,"temporary union disposed");
        WaterproofingDiagnostics.Save(path,new[]{source},null,null,null,"Source union failed before a body existed");
        data=Read(path);
        Check(data.Solids.Count==1&&data.Solids[0].Role=="source","early union failure exports sources without union or result");
        Check(data.Failure=="Source union failed before a body existed"&&data.Solids[0].Faces.Count==2,"early failure stage and original roof faces retained");
        var sheet=new Solid{Sheet=true,Faces=new List<Face>{new PlanarFace()}};
        WaterproofingDiagnostics.Save(path,new[]{source},new Element{Id=18,Geometry=new List<Solid>{sheet}});
        data=Read(path);Check(data.Solids.Count==2&&data.Solids[1].Role=="result"&&data.Solids[1].Volume==0,"successful legacy export includes zero-volume sheet");
        Check(data.Failure==null,"success no failure");
        body.Faces[1].FailProjection=true;
        WaterproofingDiagnostics.Save(path,new[]{source},null,body,XYZ.Zero,"projection failure");data=Read(path);
        Check(data.Solids[1].Faces[1].NormalSamplingError!=null&&data.Solids[1].Faces[1].Triangles.Count==1,"normal failure preserves geometry export");
        var layerInput=new List<double[][]>{new[]{new[]{1.0,2.0,3.0},new[]{2.0,2.0,3.0},new[]{1.0,3.0,3.0},new[]{0.0,0.0,-1.0},new[]{0.0,0.0,-1.0}}};
        WaterproofingDiagnostics.Save(path,new[]{source},null,null,null,"layer solver failure",layerInput,100,.1);
        data=Read(path);
        Check(data.LayerTriangles.Count==1&&data.LayerTriangles[0].Length==5,"full solver input vertices and normals serialized");
        Check(data.LayerTriangles[0][0].SequenceEqual(layerInput[0][0]),"local mesh coordinates not shifted to project frame");
        Check(data.LayerTrianglesFrame=="layer-local-feet","explicit solver coordinate frame");
        Check(data.LayerThicknessMm==100&&data.LayerAccuracyMm==.1,"solver thickness and accuracy retained");
        Console.WriteLine("PASS: "+checks+" diagnostic serialization/coordinates/sheet checks on API doubles. No native execution.");
    }
}
