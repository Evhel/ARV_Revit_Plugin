using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using ARV.Productivity;
using B = ARV.Productivity.WaterproofingProjection.Boundary;
[DataContract] class Capture { [DataMember] public List<Body> Solids { get; set; } }
[DataContract] class Body { [DataMember] public string Role { get; set; } [DataMember] public List<Surface> Faces { get; set; } }
[DataContract] class Surface { [DataMember] public double[] Normal { get; set; } [DataMember] public List<List<Edge>> EdgeLoops { get; set; } }
[DataContract] class Edge { [DataMember] public string Kind { get; set; } [DataMember] public double[][] Points { get; set; } }
class ProjectionTests
{
 static int checks;
 static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
 static IList<B> Polygon(params double[][] p){var r=new List<B>();for(int i=0;i<p.Length;i++){var a=p[i];var b=p[(i+1)%p.Length];r.Add(B.Line(a[0],a[1],b[0],b[1]));}return r;}
 static double[] P(double x,double y)=>new[]{x,y};
 static IList<B> Rect(double x,double y,double w,double h)=>Polygon(P(x,y),P(x+w,y),P(x+w,y+h),P(x,y+h));
 static IList<B> Circle(double x,double y,double radius,double angle=0,double sign=1)=>new[]{B.Arc(x,y,radius,angle,sign*Math.PI),B.Arc(x,y,radius,angle+sign*Math.PI,sign*Math.PI)};
 static bool Disjoint(params IList<B>[] regions)=>WaterproofingProjection.AreDisjoint(regions);
 static double Cross(double[] a,double[] b,double[] c)=>(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0]);
 static double IntersectionArea(IList<double[]> a,IList<double[]> b)
 {
  var p=a.ToList();
  for(int i=0;i<b.Count;i++)
  {
   var u=b[i];var v=b[(i+1)%b.Count];var q=new List<double[]>();
   for(int j=0;j<p.Count;j++)
   {
    var x=p[j];var y=p[(j+1)%p.Count];double dx=Cross(u,v,x),dy=Cross(u,v,y);
    if(dx>=0)q.Add(x);
    if((dx<0)!=(dy<0))q.Add(P(x[0]+(y[0]-x[0])*dx/(dx-dy),x[1]+(y[1]-x[1])*dx/(dx-dy)));
   }
   p=q;if(p.Count<3)return 0;
  }
  return Math.Abs(Enumerable.Range(0,p.Count).Sum(i=>Cross(p[0],p[i],p[(i+1)%p.Count])))/2;
 }
 static double Normalise(double x)=>(x%(2*Math.PI)+2*Math.PI)%(2*Math.PI);
 static IList<IList<B>> Read(string path)
 {
  Capture data;using(var input=File.OpenRead(path))data=(Capture)new DataContractJsonSerializer(typeof(Capture)).ReadObject(input);
  var source=data.Solids.Single(s=>s.Role=="union");
  var faces=source.Faces.Where(f=>f.Normal!=null&&f.Normal[2]<-1e-8).ToList();
  var anchor=faces[0].EdgeLoops[0][0].Points[0];var result=new List<IList<B>>();
  foreach(var face in faces)
  {
   var curves=new List<B>();
   foreach(var loop in face.EdgeLoops)foreach(var edge in loop)
   {
    var a=edge.Points.First();var b=edge.Points.Last();
    if(edge.Kind=="Line")curves.Add(B.Line(a[0]-anchor[0],a[1]-anchor[1],b[0]-anchor[0],b[1]-anchor[1]));
    else
    {
     if(edge.Kind!="Arc"||edge.Points.Length<3)throw new Exception("Unsupported fixture curve");
     var m=edge.Points[edge.Points.Length/2];double ux=m[0]-a[0],uy=m[1]-a[1],vx=b[0]-a[0],vy=b[1]-a[1];
     double denominator=2*(ux*vy-uy*vx),u2=ux*ux+uy*uy,v2=vx*vx+vy*vy;
     double cx=(u2*vy-v2*uy)/denominator,cy=(ux*v2-vx*u2)/denominator,radius=Math.Sqrt(cx*cx+cy*cy);
     double start=Math.Atan2(-cy,-cx),middle=Normalise(Math.Atan2(uy-cy,ux-cx)-start),end=Normalise(Math.Atan2(vy-cy,vx-cx)-start);
     curves.Add(B.Arc(a[0]+cx-anchor[0],a[1]+cy-anchor[1],radius,start,middle<=end?end:end-2*Math.PI));
    }
   }
   result.Add(curves);
  }
  return result;
 }
 static void Main(string[] args)
 {
  Check(Disjoint(Rect(0,0,10,10),Rect(10,0,10,10)),"shared full edge");
  Check(Disjoint(Rect(0,0,10,10),Rect(10,10,10,10)),"single vertex contact");
  Check(!Disjoint(Rect(0,0,10,10),Rect(9.999999,0,10,10)),"submillimetre overlap is not ignored");
  Check(!Disjoint(Rect(0,0,10,10),Rect(0,0,10,10)),"duplicate region");
  Check(!Disjoint(Rect(0,0,10,10),Rect(2,2,1,1)),"fully hidden pit face");
  var ring=Rect(0,0,20,20).Concat(Rect(5,5,10,10)).ToList();
  Check(Disjoint(ring,Rect(5,5,10,10)),"complete pit in hole with common boundary");
  Check(Disjoint(ring,Rect(6,6,8,8)),"pit strictly inside hole");
  Check(!Disjoint(ring,Rect(4.99,6,1,1)),"small pit overlap across hole boundary");
  Check(!Disjoint(Rect(-10,-.01,20,.02),Rect(-.01,-10,.02,20)),"crossing strips without contained vertices");
  Check(Disjoint(Polygon(P(0,0),P(10,0),P(0,10)),Polygon(P(10,0),P(10,10),P(0,10))),"diagonal shared seam with overlapping boxes");
  Check(Disjoint(Circle(0,0,5),Circle(10,0,5)),"tangent circles");
  Check(!Disjoint(Circle(0,0,5),Circle(9.999,0,5)),"tiny arc lens");
  Check(!Disjoint(Circle(0,0,5),Circle(0,0,2)),"concentric contained circle");
  Check(!Disjoint(Circle(0,0,5),Circle(0,0,5,.3,-1)),"coincident circles with different seams/orientations");
  Check(!Disjoint(Circle(0,0,5),Rect(4.999,-1,1,2)),"line/arc cap between curve endpoints");
  Check(Disjoint(Circle(0,0,5),Rect(5,-1,1,2)),"line/arc tangency");
  var annulus=Circle(0,0,10).Concat(Circle(0,0,5,.2,-1)).ToList();
  Check(Disjoint(annulus,Circle(0,0,5,.7)),"circular hole with coincident arcs");
  Check(!Disjoint(annulus,Circle(0,0,5.00001,.7)),"thin ring overlap");
  Check(!Disjoint(new[]{B.Line(0,0,0,0)},Rect(0,0,1,1)),"degenerate curve retains Boolean");
  Check(!Disjoint(new[]{B.Arc(0,0,double.NaN,0,1)},Rect(0,0,1,1)),"nonfinite input retains Boolean");
  var cap=new[]{B.Arc(0,0,1000,-.01,.02),B.Line(1000*Math.Cos(.01),1000*Math.Sin(.01),1000*Math.Cos(-.01),1000*Math.Sin(-.01))};
  Check(!Disjoint(cap,Rect(999.99,-1,.1,2)),"partial arc bulge overlaps despite endpoints outside");
  var semicircle=new[]{B.Arc(0,0,5,-Math.PI/2,Math.PI),B.Line(0,5,0,-5)};
  Check(Disjoint(semicircle,Rect(-2,-2,2,4)),"partial arc cap and shared straight boundary");
  Check(!Disjoint(semicircle,Rect(4.99,-.01,2,.02)),"partial arc cap intersection");
  var islands=Rect(0,0,2,2).Concat(Rect(10,0,2,2)).ToList();
  Check(Disjoint(islands,Rect(5,0,2,2)),"disconnected loops gap");
  Check(!Disjoint(islands,Rect(10.5,.5,1,1)),"overlap in second component");
  var random=new Random(73124);
  for(int n=0;n<2000;n++)
  {
   Func<double[][]> triangle=()=>{
    double x=random.NextDouble()*20,y=random.NextDouble()*20,angle=random.NextDouble()*6.28,rad=1+random.NextDouble()*10;
    return Enumerable.Range(0,3).Select(i=>P(x+rad*Math.Cos(angle+i*2*Math.PI/3),y+rad*Math.Sin(angle+i*2*Math.PI/3))).ToArray();};
   var a=triangle();var b=triangle();double area=IntersectionArea(a,b);
   if(area<1e-12||area>1e-7)Check(Disjoint(Polygon(a),Polygon(b))==(area<1e-12),"independent convex clipping "+n);
  }
  for(int n=0;n<1000;n++)
  {
   double x=random.NextDouble()*20,y=random.NextDouble()*20,r=1+random.NextDouble()*10,s=1+random.NextDouble()*10;
   bool disjoint=Math.Sqrt(x*x+y*y)>=r+s;
   Check(Disjoint(Circle(0,0,r,random.NextDouble()*6,-1),Circle(x,y,s,random.NextDouble()*6))==disjoint,"independent circle intersection "+n);
  }
  if(args.Length>0)
  {
   var actual=Read(args[0]);Check(actual.Count==24,"owner roof has 24 lower faces");
   Check(WaterproofingProjection.AreDisjoint(actual),"owner roof qualifies for zero lower-shell Boolean operations");
   for(int i=0;i<actual.Count;i++)for(int j=0;j<i;j++)Check(Disjoint(actual[i],actual[j]),"owner face pair "+i+"/"+j);
   for(int n=0;n<12;n++)Check(WaterproofingProjection.AreDisjoint(actual.OrderBy(v=>random.Next()).ToList()),"face order independent "+n);
   Console.WriteLine("Owner roof: all 24 original lower faces; 276 disjoint pairs; no closure union needed.");
  }
  Console.WriteLine("PASS: "+checks+" analytical projection checks; no native BRep or Boolean execution.");
 }
}
