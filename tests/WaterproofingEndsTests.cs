using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Autodesk.Revit.DB;
using ARV.Productivity;
namespace Autodesk.Revit.DB
{
 public class XYZ
 {
  public double X,Y,Z;public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
  public static XYZ operator +(XYZ a,XYZ b)=>new XYZ(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
  public static XYZ operator -(XYZ a,XYZ b)=>new XYZ(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
  public static XYZ operator *(XYZ a,double s)=>new XYZ(a.X*s,a.Y*s,a.Z*s);
  public static XYZ operator /(XYZ a,double s)=>a*(1/s);
  public double DotProduct(XYZ b)=>X*b.X+Y*b.Y+Z*b.Z;
  public XYZ CrossProduct(XYZ b)=>new XYZ(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
  public double GetLength()=>Math.Sqrt(DotProduct(this));
  public XYZ Normalize()=>this/GetLength();public double DistanceTo(XYZ b)=>(this-b).GetLength();
 }
 public class IntersectionResult:IDisposable{public double Distance,Parameter;public XYZ XYZPoint;public void Dispose(){}}
 public abstract class Curve
 {
  public XYZ[] Points;public bool IsBound=>true;
  public XYZ GetEndPoint(int i)=>Points[i==0?0:Points.Length-1];
  public virtual IList<XYZ> Tessellate()=>Points;
  public XYZ Evaluate(double t,bool normalized)=>this is Arc arc?arc.Evaluate(t):Points[0]*(1-t)+Points[1]*t;
  public abstract Curve CreateReversed();
 }
 public class Line:Curve
 {
  public static Line CreateBound(XYZ a,XYZ b)=>new Line{Points=new[]{a,b}};
  public override Curve CreateReversed()=>CreateBound(Points[1],Points[0]);
 }
 public class Arc:Curve
 {
  public XYZ Center,Normal;public double Radius;private XYZ U,V;private double Angle;
  public static Arc Create(XYZ a,XYZ b,XYZ mid)
  {
   var x=mid-a;var y=b-a;var n=x.CrossProduct(y).Normalize();var ex=x.Normalize();var ey=n.CrossProduct(ex);
   double cx=x.GetLength()/2,cy=(y.DotProduct(y)-2*cx*y.DotProduct(ex))/(2*y.DotProduct(ey));
   var c=a+ex*cx+ey*cy;double radius=a.DistanceTo(c);var u=(a-c)/radius;var v=n.CrossProduct(u);
   double end=Math.Atan2((b-c).DotProduct(v),(b-c).DotProduct(u));if(end<0)end+=2*Math.PI;
   return new Arc{Points=new[]{a,mid,b},Center=c,Normal=n,Radius=radius,U=u,V=v,Angle=end};
  }
  public XYZ Evaluate(double t)=>Center+(U*Math.Cos(t*Angle)+V*Math.Sin(t*Angle))*Radius;
  public IntersectionResult Project(XYZ p)
  {
   var q=p-Center;double theta=Math.Atan2(q.DotProduct(V),q.DotProduct(U));if(theta<0)theta+=2*Math.PI;
   var on=Center+(U*Math.Cos(theta)+V*Math.Sin(theta))*Radius;
   return new IntersectionResult{XYZPoint=on,Distance=p.DistanceTo(on),Parameter=theta};
  }
  public double ComputeNormalizedParameter(double parameter)=>parameter/Angle;
  public override Curve CreateReversed()=>Create(Points[2],Points[0],Points[1]);
 }
 public class UnsupportedCurve:Curve{public override Curve CreateReversed()=>new UnsupportedCurve{Points=Points.Reverse().ToArray()};}
 public class CurveLoop:List<Curve>{public static CurveLoop Create(IList<Curve> curves){var loop=new CurveLoop();loop.AddRange(curves);return loop;}}
 public class PlanarFace{public XYZ FaceNormal,Origin;public IList<CurveLoop> Loops;public IList<CurveLoop> GetEdgesAsCurveLoops()=>Loops;}
}
[DataContract] class Root{[DataMember] public List<Body> Solids {get;set;}}
[DataContract] class Body{[DataMember] public string Role {get;set;}[DataMember] public List<Patch> Faces {get;set;}}
[DataContract] class Patch{[DataMember] public double[] Origin {get;set;}[DataMember] public double[] Normal {get;set;}[DataMember] public List<List<Edge>> EdgeLoops {get;set;}}
[DataContract] class Edge{[DataMember] public string Kind {get;set;}[DataMember] public double[][] Points {get;set;}}
[DataContract] class Output{[DataMember] public int FaceIndex {get;set;}[DataMember] public double[][] Points {get;set;}}
class EndTests
{
 const double Mm=1.0/304.8;static int checks;
 static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
 static XYZ P(double x,double y,double z)=>new XYZ(x*Mm,y*Mm,z*Mm);
 static string Key(Curve curve)
 {
  var values=curve.Tessellate().Select(p=>string.Join(",",new[]{p.X,p.Y,p.Z}.Select(v=>Math.Round(v,9).ToString("F9",CultureInfo.InvariantCulture))));
  var forward=string.Join(";",values);var backward=string.Join(";",values.Reverse());
  return curve.GetType().Name+":"+(string.CompareOrdinal(forward,backward)<0?forward:backward);
 }
 static IList<PlanarFace> Strip(double length=6700,double width=825,double height=200,double shift=1.2,double bulge=.9,bool curved=true,double angle=45)
 {
  var a=P(shift,0,0);var b=P(length+shift,0,0);var oa=P(shift-2,-width,0);var ob=P(length+shift+2,-width,0);var m=(oa+ob)*.5;
  double run=height/Math.Tan(angle*Math.PI/180);var ua=P(0,run,height);var ub=P(length,run,height);
  Curve sideB=curved?(Curve)Arc.Create(b,ob,(b+ob)*.5+P(bulge,0,0)):Line.CreateBound(b,ob);
  Curve sideA=curved?(Curve)Arc.Create(oa,a,(oa+a)*.5+P(bulge,0,0)):Line.CreateBound(oa,a);
  var flat=new PlanarFace{FaceNormal=new XYZ(0,0,-1),Origin=a,Loops=new[]{CurveLoop.Create(new[]{Line.CreateBound(a,b),sideB,Line.CreateBound(ob,m),Line.CreateBound(m,oa),sideA})}};
  var n=new XYZ(0,Math.Sin(angle*Math.PI/180),-Math.Cos(angle*Math.PI/180));
  var slope=new PlanarFace{FaceNormal=n,Origin=a,Loops=new[]{CurveLoop.Create(new Curve[]{Line.CreateBound(b,a),Line.CreateBound(a,ua),Line.CreateBound(ua,ub),Line.CreateBound(ub,b)})}};
  var bg=new PlanarFace{FaceNormal=new XYZ(0,0,-1),Origin=ua,Loops=new[]{CurveLoop.Create(new Curve[]{Line.CreateBound(ub,ua),Line.CreateBound(ua,ua+P(0,1000,0)),Line.CreateBound(ua+P(0,1000,0),ub+P(0,1000,0)),Line.CreateBound(ub+P(0,1000,0),ub)})}};
  return new List<PlanarFace>{bg,flat,slope};
 }
 static IList<PlanarFace> Move(IList<PlanarFace> faces,XYZ shift)
 {
  return faces.Select(f=>new PlanarFace{FaceNormal=f.FaceNormal,Origin=f.Origin+shift,Loops=f.Loops.Select(l=>CurveLoop.Create(l.Select(c=>c is Line?(Curve)Line.CreateBound(c.GetEndPoint(0)+shift,c.GetEndPoint(1)+shift):c is Arc?Arc.Create(c.GetEndPoint(0)+shift,c.GetEndPoint(1)+shift,c.Tessellate()[1]+shift):(Curve)new UnsupportedCurve{Points=c.Tessellate().Select(p=>p+shift).ToArray()}).ToList())).ToList()}).ToList();
 }
 static WaterproofingEnds.Change Verify(IList<PlanarFace> faces,int count,string label)
 {
  var before=faces.Select(f=>string.Join("|",f.Loops.SelectMany(l=>l).Select(Key))).ToArray();
  var result=WaterproofingEnds.Create(faces,Key,.8*Mm);
  Check(result.Steps==count,label+" step count");Check(result.Loops.Count==2*count,label+" paired faces");
  Check(result.MaxMove<=5*Mm,label+" 5 mm bound");
  for(int i=0;i<faces.Count;i++)Check(before[i]==string.Join("|",faces[i].Loops.SelectMany(l=>l).Select(Key)),label+" source untouched");
  foreach(var pair in result.Loops)
  {
   Check(pair.Value.Count==1&&pair.Value[0].Count==4&&pair.Value[0].All(c=>c is Line),label+" four straight edges");
   foreach(var c in pair.Value[0])
   {
    Check(c.GetEndPoint(0).DistanceTo(c.GetEndPoint(1))>=.8*Mm,label+" no short edge");
    foreach(var p in c.Tessellate())Check(Math.Abs((p-faces[pair.Key].Origin).DotProduct(faces[pair.Key].FaceNormal))<1e-8,label+" support plane preserved");
   }
  }
  var keys=faces.SelectMany((f,i)=>(result.Loops.ContainsKey(i)?result.Loops[i]:f.Loops).SelectMany(l=>l)).GroupBy(Key).ToDictionary(g=>g.Key,g=>g.Count());
  var originalKeys=faces.SelectMany(f=>f.Loops.SelectMany(l=>l)).GroupBy(Key).ToDictionary(g=>g.Key,g=>g.Count());
  Check(keys.All(kv=>kv.Value<=2||(originalKeys.ContainsKey(kv.Key)&&kv.Value<=originalKeys[kv.Key])),label+" no new non-manifold edge");
  foreach(var pair in result.Loops)Check(pair.Value[0].Count(c=>keys[Key(c)]==2)>=1,label+" corrected face remains stitched");
  return result;
 }
 static IList<PlanarFace> Read(string path)
 {
  Root data;using(var file=File.OpenRead(path))data=(Root)new DataContractJsonSerializer(typeof(Root)).ReadObject(file);
  Func<double[],XYZ> point=p=>new XYZ(p[0],p[1],p[2]);
  return data.Solids.Single(b=>b.Role=="result").Faces.Select(f=>new PlanarFace{Origin=point(f.Origin),FaceNormal=point(f.Normal),Loops=f.EdgeLoops.Select(l=>CurveLoop.Create(l.Select(c=>c.Kind=="Line"?(Curve)Line.CreateBound(point(c.Points[0]),point(c.Points[c.Points.Length-1])):c.Kind=="Arc"?Arc.Create(point(c.Points[0]),point(c.Points[c.Points.Length-1]),point(c.Points[c.Points.Length/2])):(Curve)new UnsupportedCurve{Points=c.Points.Select(point).ToArray()}).ToList())).ToList()}).ToList();
 }
 static void Main(string[] args)
 {
  var one=Strip();var result=Verify(one,1,"curved ends");Check(result.MaxMove>Mm,"actual move measured");
  var upper=one[2].Loops[0][2];Check(result.Loops[2][0].Any(c=>Object.ReferenceEquals(c,upper)),"native upper edge reused");
  Check(result.Loops[1][0].Select(Key).Intersect(result.Loops[2][0].Select(Key)).Count()==1,"lower edge shared exactly");
  Verify(Strip(12345,600,350,2,.4,false,32),1,"dimensions and slope not hardcoded");
  var moved=Verify(Move(one,P(1234000,-2100000,534000)),1,"large coordinates");Check(Math.Abs(moved.MaxMove-result.MaxMove)<1e-8,"translation independent");
  Verify(one.Concat(Move(Strip(9200,1200,450,-1.7,.3),P(100000,100000,10000))).ToList(),2,"two independent steps");
  Verify(Strip(6700,825,200,2.999,0,false),1,"4.999 mm accepted");
  Verify(Strip(6700,825,200,3.001,0,false),0,"5.001 mm retained");
  Verify(Strip(6700,825,200,7,.2),0,"over 5 mm unchanged");
  var mixed=Verify(one.Concat(Move(Strip(6700,825,200,7,.2),P(100000,100000,0))).ToList(),1,"one over limit does not cancel other");Check(mixed.Skipped==1,"skipped step reported");
  var protectedResult=WaterproofingEnds.Create(one,Key,.8*Mm,new[]{Key(one[1].Loops[0][1])});
  Check(protectedResult.Steps==0&&protectedResult.Loops.Count==0,"shared edge of a ruled neighbour prevents end movement");
  var otherProtected=WaterproofingEnds.Create(one,Key,.8*Mm,new[]{"unrelated ruled boundary"});
  Check(otherProtected.Steps==1,"unrelated ruled boundary does not disable independent end correction");
  var arcPeak=Strip(6700,1000,200,.1,0);var loop=arcPeak[1].Loops[0];var a=loop[0].GetEndPoint(0);var oa=loop[3].GetEndPoint(1);
  // Endpoints are within the limit, but the circular arc bulges beyond 5 mm.
  loop[4]=Arc.Create(oa,a,P(4.99,-500,0));
  var peakArc=(Arc)loop[4];Check(peakArc.Points.Concat(new[]{peakArc.Evaluate(.5)}).All(v=>Math.Abs(v.X)<5*Mm),"endpoints and midpoint alone miss the arc extreme");
  Check(Enumerable.Range(0,1001).Max(i=>peakArc.Evaluate(i/1000.0).X)>5*Mm,"arc extreme actually exceeds limit");
  Verify(arcPeak,0,"arc interior beyond limit");
  var unsupported=Strip();unsupported[1].Loops[0][1]=new UnsupportedCurve{Points=unsupported[1].Loops[0][1].Tessellate().ToArray()};Verify(unsupported,0,"unsupported curve retained");
  var holes=Strip();holes[1].Loops=holes[1].Loops.Concat(new[]{CurveLoop.Create(new Curve[]{Line.CreateBound(P(5,-5,0),P(10,-5,0)),Line.CreateBound(P(10,-5,0),P(5,-10,0)),Line.CreateBound(P(5,-10,0),P(5,-5,0))})}).ToList();Verify(holes,0,"holes protected");
  Verify(one.Concat(one).ToList(),0,"ambiguous adjacency protected");
  var shortResult=WaterproofingEnds.Create(one,Key,400*Mm);Check(shortResult.Steps==0,"short-edge threshold respected");
  if(args.Length>2&&args[2]=="rounded")
  {
   var faces=Read(args[0]);
   var actual=WaterproofingEnds.Create(faces,Key,.8*Mm);
   Check(actual.RoundedEnds==2,"two shallow arcs on the outer platform are straightened");
   Check(actual.Loops.ContainsKey(18),"the right rounded platform is corrected");
   Check(actual.Loops[18][0].All(c=>c is Line),"only its rounded ends are replaced with chords");
   Check(!actual.Loops.ContainsKey(0),"the principal foundation curves and holes are retained");
   Check(actual.Merged.Count==1 && actual.Merged.All(i=>i==19||i==20),"coplanar split removed");
   var slope=actual.Loops[actual.Merged.Contains(19)?20:19][0];
   Check(slope.Select(Key).Intersect(actual.Loops[18][0].Select(Key)).Count()==1,"single lower seam");
   Check(slope.Select(Key).Intersect(faces[0].Loops.SelectMany(l=>l).Select(Key)).Count()==2,"upper edges retained");
   Check(actual.MaxMove<=5*Mm,"the correction remains within 5 mm");
   Console.WriteLine("Rounded ends: "+actual.RoundedEnds+"; maximum contour correction: "+(actual.MaxMove*304.8).ToString("F9",CultureInfo.InvariantCulture)+" mm");
  }
  else if(args.Length>0)
  {
   var faces=Read(args[0]);var actual=Verify(faces,2,"owner export");
   Check(actual.Loops.Keys.OrderBy(i=>i).SequenceEqual(args.Length>2&&args[2]=="fixture"?new[]{1,2,4,5}:new[]{20,21,22,23}),"only two edge strips changed, all pits/background retained");
   Console.WriteLine("Measured contour correction bound: "+(actual.MaxMove*304.8).ToString("F9",CultureInfo.InvariantCulture)+" mm");
   if(args.Length>1)using(var output=File.Create(args[1]))new DataContractJsonSerializer(typeof(List<Output>)).WriteObject(output,actual.Loops.Select(kv=>new Output{FaceIndex=kv.Key,Points=kv.Value[0].Select(c=>new[]{c.GetEndPoint(0).X,c.GetEndPoint(0).Y,c.GetEndPoint(0).Z}).ToArray()}).ToList());
  }
  Console.WriteLine("PASS: "+checks+" actual end-normalisation checks on API doubles; native roof creation not executed.");
 }
}
