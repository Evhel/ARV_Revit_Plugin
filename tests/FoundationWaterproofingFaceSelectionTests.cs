using System;
using System.Collections.Generic;
using System.Linq;
using ARV.Productivity;
using Autodesk.Revit.DB;
namespace Autodesk.Revit.DB
{
    public class XYZ
    {
        public double X,Y,Z;
        public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
        public static XYZ operator +(XYZ a,XYZ b)=>new XYZ(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static XYZ operator /(XYZ a,double s)=>new XYZ(a.X/s,a.Y/s,a.Z/s);
        public XYZ Normalize(){double l=Math.Sqrt(X*X+Y*Y+Z*Z);return this/l;}
    }
    public class UV{public double U,V;public UV(double u,double v){U=u;V=v;}}
    public class IntersectionResult:IDisposable{public UV UVPoint;public void Dispose(){}}
    public class MeshTriangle
    {
        public XYZ[] Points;public XYZ get_Vertex(int i)=>Points[i];
    }
    public class Mesh:IDisposable
    {
        public IList<XYZ> Vertices=new List<XYZ>{new XYZ(0,0,0),new XYZ(1,0,0),new XYZ(0,1,0)};
        public int NumTriangles=1;public bool Disposed;
        public MeshTriangle get_Triangle(int i)=>new MeshTriangle{Points=new[]{Vertices[0],Vertices[1],Vertices[2]}};
        public void Dispose(){Disposed=true;}
    }
    public class Face
    {
        public Func<UV,XYZ> Normal=p=>new XYZ(1,0,0);
        public Mesh Mesh=new Mesh();public bool ProjectFails;public int Calls;
        public Mesh Triangulate()=>Mesh;
        public IntersectionResult Project(XYZ p)=>ProjectFails?null:new IntersectionResult{UVPoint=new UV(p.X,p.Y)};
        public XYZ ComputeNormal(UV p){Calls++;return Normal(p);}
    }
    public class RuledFace:Face{}
    public class PlanarFace:Face{public XYZ FaceNormal;}
    public class CylindricalFace:Face{public XYZ Axis;}
    public class Solid{public IList<Face> Faces=new List<Face>();}
}
class FoundationWaterproofingFaceSelectionTests
{
    static int checks;
    static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
    static PlanarFace Flat(double z)=>new PlanarFace{FaceNormal=new XYZ(0,0,z)};
    static Solid With(Face extra)=>new Solid{Faces=new List<Face>{Flat(-1),extra}};
    static void Rejected(Solid solid,string expected,string label)
    {
        try{WaterproofingFaceSelection.SelectBottoms(solid);throw new Exception("Not rejected: "+label);}
        catch(InvalidOperationException ex){Check(ex.Message.Contains(expected),label);}
    }
    static void Main()
    {
        var bottom=Flat(-1);var slope=new PlanarFace{FaceNormal=new XYZ(0.6,0,-0.8)};
        var source=new Solid{Faces=new List<Face>{Flat(1),Flat(0),bottom,slope}};
        var result=WaterproofingFaceSelection.SelectBottoms(source);
        Check(result.Count==2,"only bottom and slope");Check(Object.ReferenceEquals(result[0],bottom)&&Object.ReferenceEquals(result[1],slope),"native faces retained unchanged");
        var top=new Face{Normal=p=>new XYZ(0,0,1)};
        Check(WaterproofingFaceSelection.SelectBottoms(With(top)).Count==1,"curved upper surface ignored");
        Check(top.Calls==4&&top.Mesh.Disposed,"sample vertices and interior; dispose mesh");
        var side=new Face{Normal=p=>new XYZ(1,0,0)};
        Check(WaterproofingFaceSelection.SelectBottoms(With(side)).Count==1,"curved vertical side ignored");
        var cylinder=new CylindricalFace{Axis=new XYZ(0,0,2),ProjectFails=true};
        Check(WaterproofingFaceSelection.SelectBottoms(With(cylinder)).Count==1&&cylinder.Calls==0,"vertical analytical cylinder");
        var tinyTilt=new CylindricalFace{Axis=new XYZ(0.0001,0,1),Normal=p=>new XYZ(1,0,-0.0001)};
        Check(WaterproofingFaceSelection.SelectBottoms(With(tinyTilt)).Count==1&&tinyTilt.Calls>0,
            "slightly tilted cylinder is classified by sampled normals");
        var curvedBottom=new Face{Normal=p=>new XYZ(0,0,-1)};
        Rejected(With(curvedBottom),"НИЖНЯЯ","curved bottom not silently dropped");
        Check(curvedBottom.Mesh.Disposed,"mesh disposed on rejection");
        var mixed=new Face{Normal=p=>new XYZ(0,0,p.U>0.9?-1:1)};
        Rejected(With(mixed),"НИЖНЯЯ","mixed face with downward area");
        var interior=new Face{Normal=p=>new XYZ(0,0,p.U>0.2&&p.U<0.5&&p.V>0.2&&p.V<0.5?-1:1)};
        Rejected(With(interior),"НИЖНЯЯ","interior downward part, vertices point up");
        Rejected(new Solid{Faces=new List<Face>{Flat(1),side}},"Нет нижних","no bottom");
        Rejected(With(new Face{ProjectFails=true}),"Не удалось определить","failed projection explicit error");
        Rejected(With(new Face{Normal=p=>new XYZ(0,0,double.NaN)}),"Не удалось определить","invalid normal");
        Rejected(With(new Face{Mesh=new Mesh{NumTriangles=0}}),"Не удалось определить","empty mesh");
        // Threshold is a direction precision, not a vertex adjustment tolerance.
        var nearVertical=new Face{Normal=p=>new XYZ(1,0,-1e-10)};
        Check(WaterproofingFaceSelection.SelectBottoms(With(nearVertical)).Count==1,"normal precision");
        Check(source.Faces.Count==4&&bottom.FaceNormal.Z==-1&&slope.FaceNormal.Z==-0.8,"source unchanged");
        // Normal Z values from the actual source and Boolean RuledFace export.
        // No project coordinates or element identifiers are embedded in this fixture.
        double[] wallZ={4.13479635918814e-6,-2.8807464461024295e-5,0.0001201361247624373,-0.00012570009374520772,
            -4.2168009965863073e-7,9.693947387683194e-6,-3.7951577633941256e-6,-3.2398200543159014e-5,
            -4.8869702004912306e-5,-0.00021405884232764697,-0.0002537487781176558,-9.193325949720126e-5,
            -6.871471081053725e-5,-0.00011852516115626229,9.762585402148575e-5};
        var ruled=new RuledFace();ruled.Mesh.Vertices=new List<XYZ>();
        for(int i=0;i<wallZ.Length;i++)ruled.Mesh.Vertices.Add(new XYZ(i,i%2,0));
        ruled.Normal=p=>{double z=wallZ[Math.Max(0,Math.Min(wallZ.Length-1,(int)Math.Round(p.U)))];return new XYZ(Math.Sqrt(1-z*z),0,z);};
        var originalVertices=ruled.Mesh.Vertices.ToArray();
        Check(WaterproofingFaceSelection.SelectBottoms(With(ruled)).Count==1,"actual near-vertical RuledFace is a side wall");
        Check(ruled.Calls==wallZ.Length+1,"all regression vertices and triangle interior inspected");
        Check(originalVertices.Select((p,i)=>Object.ReferenceEquals(p,ruled.Mesh.Vertices[i])&&p.X==i&&p.Y==i%2&&p.Z==0).All(v=>v),"side geometry retained");
        Func<double,RuledFace> tilted=degrees=>new RuledFace{Normal=p=>new XYZ(Math.Cos(degrees*Math.PI/180),0,-Math.Sin(degrees*Math.PI/180))};
        Check(WaterproofingFaceSelection.SelectBottoms(With(tilted(0.0999))).Count==1,"inside angular side-wall limit");
        Rejected(With(tilted(0.1001)),"НИЖНЯЯ","outside angular side-wall limit");
        Rejected(With(tilted(1)),"НИЖНЯЯ","one degree curved slope not silently dropped");
        var mixedRuled=tilted(0.01);mixedRuled.Normal=p=>new XYZ(1,0,p.U>0.9?-0.5:-0.0001);
        Rejected(With(mixedRuled),"НИЖНЯЯ","near-vertical region does not hide a genuine downward region");
        Console.WriteLine("PASS: "+checks+" actual face-selection checks on API doubles. No native geometry execution.");
    }
}
