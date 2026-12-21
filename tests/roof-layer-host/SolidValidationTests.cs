using System;
using System.Collections.Generic;
using System.Linq;
using ARV.RoofLayerHost;
using Autodesk.Revit.DB;
namespace Autodesk.Revit.DB
{
 public class XYZ
 {
  public double X,Y,Z;public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
  public static XYZ operator +(XYZ a,XYZ b)=>new XYZ(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
  public static XYZ operator /(XYZ a,double s)=>new XYZ(a.X/s,a.Y/s,a.Z/s);
  public double DistanceTo(XYZ p)=>Math.Sqrt((X-p.X)*(X-p.X)+(Y-p.Y)*(Y-p.Y)+(Z-p.Z)*(Z-p.Z));
 }
 public class Transform{public XYZ OfPoint(XYZ p)=>p;}
 public class BoundingBoxXYZ:IDisposable{public XYZ Min,Max;public Transform Transform=new Transform();public void Dispose(){}}
 public class IntersectionResult:IDisposable{public double Distance,Parameter;public XYZ XYZPoint;public void Dispose(){}}
 public class Curve:IDisposable
 {
  public XYZ A,B;public bool IsBound=>true;public bool IsCyclic=>false;public double Period=>throw new InvalidOperationException();
  public static int ProjectionCalls;
  public XYZ GetEndPoint(int i)=>i==0?A:B;
  public XYZ Evaluate(double t,bool normalized)=>new XYZ(A.X+(B.X-A.X)*t,A.Y+(B.Y-A.Y)*t,A.Z+(B.Z-A.Z)*t);
  public double ComputeNormalizedParameter(double parameter)=>parameter;
  public IntersectionResult Project(XYZ p)
  {
   ProjectionCalls++;double dx=B.X-A.X,dy=B.Y-A.Y,dz=B.Z-A.Z;
   double t=((p.X-A.X)*dx+(p.Y-A.Y)*dy+(p.Z-A.Z)*dz)/(dx*dx+dy*dy+dz*dz);
   var q=Evaluate(t,true);return new IntersectionResult{XYZPoint=q,Parameter=t,Distance=q.DistanceTo(p)};
  }
  public void Dispose(){}
 }
 public class Line:Curve{public static Line CreateBound(XYZ a,XYZ b)=>new Line{A=a,B=b};}
 public enum SolidCurveIntersectionMode{CurveSegmentsInside}
 public class SolidCurveIntersectionOptions:IDisposable{public SolidCurveIntersectionMode ResultType;public void Dispose(){}}
 public class SolidCurveIntersection:IDisposable{public List<Curve> Segments=new List<Curve>();public int SegmentCount=>Segments.Count;public Curve GetCurveSegment(int i)=>Segments[i];public void Dispose(){}}
 public class MeshTriangle{public XYZ[] Points;public XYZ get_Vertex(int i)=>Points[i];}
 public class Mesh:IDisposable
 {
  public XYZ[] Vertices;public int NumTriangles=>2;
  public MeshTriangle get_Triangle(int i)=>new MeshTriangle{Points=i==0?new[]{Vertices[0],Vertices[1],Vertices[2]}:new[]{Vertices[0],Vertices[2],Vertices[3]}};
  public void Dispose(){}
 }
 public class Face
 {
  public int Axis;public double Value;public double[] Min,Max,Hole;public bool Empty,RoundMesh,RejectBoundaryProjection;public double MeshNoise;
  public Mesh Triangulate()
  {
   if(Empty)return null;
   var axes=Enumerable.Range(0,3).Where(i=>i!=Axis).ToArray();var points=new List<XYZ>();
   foreach(var uv in new[]{new[]{0,0},new[]{1,0},new[]{1,1},new[]{0,1}})
   {
    var p=new double[3];p[Axis]=Value;p[axes[0]]=uv[0]==0?Min[axes[0]]:Max[axes[0]];p[axes[1]]=uv[1]==0?Min[axes[1]]:Max[axes[1]];
    for(int k=0;k<3;k++){p[k]-=MeshNoise;if(RoundMesh)p[k]=(double)(float)p[k];}points.Add(new XYZ(p[0],p[1],p[2]));
   }
   return new Mesh{Vertices=points.ToArray()};
  }
  public IList<List<Curve>> GetEdgesAsCurveLoops()
  {
   var axes=Enumerable.Range(0,3).Where(i=>i!=Axis).ToArray();var points=new List<XYZ>();
   foreach(var uv in new[]{new[]{0,0},new[]{1,0},new[]{1,1},new[]{0,1}})
   {
    var p=new double[3];p[Axis]=Value;p[axes[0]]=uv[0]==0?Min[axes[0]]:Max[axes[0]];p[axes[1]]=uv[1]==0?Min[axes[1]]:Max[axes[1]];points.Add(new XYZ(p[0],p[1],p[2]));
   }
   return new[]{Enumerable.Range(0,4).Select(i=>(Curve)Line.CreateBound(points[i],points[(i+1)%4])).ToList()};
  }
  public IntersectionResult Project(XYZ point)
  {
   var q=new[]{point.X,point.Y,point.Z};double distance=Math.Abs(q[Axis]-Value);q[Axis]=Value;
   for(int i=0;i<3;i++)if(i!=Axis&&(q[i]<Min[i]-1e-12||q[i]>Max[i]+1e-12))return null;
   if(RejectBoundaryProjection&&Enumerable.Range(0,3).Any(i=>i!=Axis&&(Math.Abs(q[i]-Min[i])<1e-12||Math.Abs(q[i]-Max[i])<1e-12)))return null;
   if(Axis==2&&Hole!=null&&q[0]>Hole[0]&&q[0]<Hole[1]&&q[1]>Hole[2]&&q[1]<Hole[3])return null;
   return new IntersectionResult{Distance=distance,XYZPoint=new XYZ(q[0],q[1],q[2])};
  }
 }
 public class Solid
 {
  public List<Face> Faces=new List<Face>();public double[] Min,Max,Hole;public int RayCalls;public bool SkipBoundaryRays;
  public double Volume=>( (Max[0]-Min[0])*(Max[1]-Min[1])-(Hole==null?0:(Hole[1]-Hole[0])*(Hole[3]-Hole[2])) )*(Max[2]-Min[2]);
  public BoundingBoxXYZ GetBoundingBox()=>new BoundingBoxXYZ{Min=new XYZ(Min[0],Min[1],Min[2]),Max=new XYZ(Max[0],Max[1],Max[2])};
  public SolidCurveIntersection IntersectWithCurve(Curve line,SolidCurveIntersectionOptions options)
  {
   RayCalls++;var r=new SolidCurveIntersection();double x=line.A.X,y=line.A.Y;
   if(x<Min[0]||x>Max[0]||y<Min[1]||y>Max[1])return r;
   if(SkipBoundaryRays&&(Math.Abs(x-Min[0])<1e-12||Math.Abs(x-Max[0])<1e-12||Math.Abs(y-Min[1])<1e-12||Math.Abs(y-Max[1])<1e-12))return r;
   if(Hole!=null&&x>Hole[0]&&x<Hole[1]&&y>Hole[2]&&y<Hole[3])return r;
   r.Segments.Add(Line.CreateBound(new XYZ(x,y,Min[2]),new XYZ(x,y,Max[2])));return r;
  }
  public static Solid Box(double x0,double y0,double z0,double x1,double y1,double z1,double[] hole=null)
  {
   var s=new Solid{Min=new[]{x0,y0,z0},Max=new[]{x1,y1,z1},Hole=hole};
   for(int i=0;i<3;i++)foreach(double v in new[]{s.Min[i],s.Max[i]})s.Faces.Add(new Face{Axis=i,Value=v,Min=s.Min,Max=s.Max,Hole=i==2?hole:null});
   if(hole!=null)
    for(int i=0;i<2;i++)foreach(double v in new[]{hole[2*i],hole[2*i+1]})s.Faces.Add(new Face{Axis=i,Value=v,Min=new[]{hole[0],hole[2],z0},Max=new[]{hole[1],hole[3],z1}});
   return s;
  }
 }
}
class QueryTests
{
 static int checks;
 static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
 static void Reject(Action action,string label){try{action();throw new Exception("Expected rejection: "+label);}catch(InvalidOperationException){checks++;}}
 static void Main()
 {
  var source=Solid.Box(0,0,-2.1,10,10,0);var upper=Solid.Box(0,0,-1,10,10,0);
  SolidValidation.Contains(source,new[]{upper});checks++;
  Check(source.RayCalls>0,"interior bottom queried by sections");
  source.RayCalls=0;SolidValidation.Contains(source,new[]{Solid.Box(0,0,-2.1,10,10,0)});
  Check(source.RayCalls==0,"coincident boundary accepted without volume operation");
  SolidValidation.Contains(source,new[]{Solid.Box(1,1,-1.5,2,2,-.5)});checks++;
  SolidValidation.Contains(source,new[]{Solid.Box(1,1,-1,2,2,0),Solid.Box(5,5,-1,6,6,0)});checks++;
  Reject(()=>SolidValidation.Contains(source,new[]{Solid.Box(0,0,-1,10.01,10,0)}),"outside bbox");
  Reject(()=>SolidValidation.Contains(source,new[]{Solid.Box(0,0,-2.2,10,10,0)}),"below source");
  var hole=Solid.Box(0,0,-2.1,10,10,0,new[]{4.0,6.0,4.0,6.0});
  SolidValidation.Contains(hole,new[]{Solid.Box(1,1,-1,2,2,0)});checks++;
  Reject(()=>SolidValidation.Contains(hole,new[]{Solid.Box(4.5,4.5,-1,5.5,5.5,0)}),"inside opening rejected");
  SolidValidation.Same(new[]{upper},new[]{Solid.Box(0,0,-1,10,10,0)});checks++;
  SolidValidation.Same(new[]{upper},new[]{Solid.Box(0,0,-1,5,10,0),Solid.Box(5,0,-1,10,10,0)});checks++;
  Reject(()=>SolidValidation.Same(new[]{upper},new[]{Solid.Box(.01,0,-1,10.01,10,0)}),"equal-volume shifted body rejected");
  Reject(()=>SolidValidation.Same(new[]{upper},new[]{Solid.Box(0,0,-1,5,20,0)}),"equal-volume wrong shape rejected");
  Reject(()=>SolidValidation.Same(new[]{upper},new[]{Solid.Box(0,0,-1,5,10,0)}),"lost body rejected");
  Reject(()=>SolidValidation.Same(new Solid[0],new[]{upper}),"empty reference");
  Reject(()=>SolidValidation.Same(new[]{upper},new Solid[0]),"empty result");
  var bad=Solid.Box(0,0,-1,10,10,0);bad.Faces[0].Empty=true;
  Reject(()=>SolidValidation.Contains(source,new[]{bad}),"uninspectable geometry fails closed");
  Check(upper.Min[2]==-1&&source.Min[2]==-2.1&&upper.Max[0]==10,"no coordinates changed");
  var exact=Solid.Box(33.185455,135.698155,3.1777516,43.285455,145.798155,3.5058356);
  var rounded=Solid.Box(33.185455,135.698155,3.1777516,43.285455,145.798155,3.5058356);
  foreach(var face in rounded.Faces)face.RoundMesh=true;
  SolidValidation.Same(new[]{exact},new[]{rounded});checks++;
  var noisy=Solid.Box(33.185455,135.698155,3.1777516,43.285455,145.798155,3.5058356);
  foreach(var face in noisy.Faces)face.MeshNoise=1e-5;
  Curve.ProjectionCalls=0;SolidValidation.Same(new[]{exact},new[]{noisy});checks++;
  Check(Curve.ProjectionCalls>0,"trimmed mesh vertices returned to native boundary");
  Check(noisy.Min[0]==exact.Min[0]&&noisy.Max[2]==exact.Max[2],"only sample coordinates are corrected");
  var shifted=Solid.Box(33.185465,135.698155,3.1777516,43.285465,145.798155,3.5058356);
  foreach(var face in shifted.Faces)face.RoundMesh=true;
  Reject(()=>SolidValidation.Same(new[]{exact},new[]{shifted}),"real shift still rejected despite noisy mesh");
  var trimBoundary=Solid.Box(33.185455,135.698155,3.1777516,43.285455,145.798155,3.5058356);
  trimBoundary.SkipBoundaryRays=true;foreach(var face in trimBoundary.Faces)face.RejectBoundaryProjection=true;
  SolidValidation.Same(new[]{trimBoundary},new[]{exact});checks++;
  var sourceTop=1110.0/304.8;var micro=0.000232/304.8;
  var full=Solid.Box(0,0,0,10,10,sourceTop);
  var prefix=Solid.Box(0,0,sourceTop-100.0/304.8,10,10,sourceTop+micro);
  SolidValidation.Contains(full,new[]{prefix});checks++;
  var almost=0.00099/304.8;
  SolidValidation.Same(new[]{exact},new[]{Solid.Box(exact.Min[0],exact.Min[1],exact.Min[2]+almost,exact.Max[0],exact.Max[1],exact.Max[2]+almost)});checks++;
  var outside=0.0011/304.8;
  Reject(()=>SolidValidation.Contains(full,new[]{Solid.Box(0,0,sourceTop-.1,10,10,sourceTop+outside)}),"above geometric comparison tolerance");
  Reject(()=>SolidValidation.Contains(full,new[]{Solid.Box(0,0,-outside,10,10,.1)}),"below geometric comparison tolerance");
  var deviation=0.001145/304.8;
  var copy=Solid.Box(0,0,-deviation,10,10,sourceTop-deviation);
  SolidValidation.Same(new[]{full},new[]{copy},familyCopy:true);checks++;
  Reject(()=>SolidValidation.Same(new[]{full},new[]{copy}),"original precision retained");
  var realMove=0.011/304.8;
  Reject(()=>SolidValidation.Same(new[]{full},new[]{Solid.Box(0,0,-realMove,10,10,sourceTop-realMove)},familyCopy:true),"family shift above limit");
  var diagonal=0.0008/304.8;
  Reject(()=>SolidValidation.Same(new[]{exact},new[]{Solid.Box(exact.Min[0]+diagonal,exact.Min[1]+diagonal,exact.Min[2],exact.Max[0]+diagonal,exact.Max[1]+diagonal,exact.Max[2])}),"diagonal distance still checked beyond component bbox margin");
  Console.WriteLine("PASS: "+checks+" containment/boundary checks on actual validator with query doubles. No Boolean API available in doubles; no native Revit execution.");
 }
}
