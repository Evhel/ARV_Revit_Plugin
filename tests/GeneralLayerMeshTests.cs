using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using ARV.Productivity;
using V=ARV.Productivity.GeneralLayerMesh.V;
using T=ARV.Productivity.GeneralLayerMesh.Triangle;
[DataContract] class MeshCapture{[DataMember]public List<MeshBody> Solids{get;set;}[DataMember]public List<double[][]> LayerTriangles{get;set;}[DataMember]public double? LayerThicknessMm{get;set;}[DataMember]public double? LayerAccuracyMm{get;set;}}
[DataContract] class MeshBody{[DataMember]public string Role{get;set;}[DataMember]public List<MeshFace> Faces{get;set;}}
[DataContract] class MeshFace{[DataMember]public double[] Normal{get;set;}[DataMember]public List<double[][]> NormalSamples{get;set;}[DataMember]public List<double[][]> Triangles{get;set;}}
class GeneralLayerMeshTests
{
 static int checks;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
 static void Near(double a,double b,double tolerance,string name)=>Check(Math.Abs(a-b)<=tolerance,name+": "+a+" != "+b);
 static V P(double x,double y,double z=0)=>new V(x,y,z);
 static List<T> Rect(double x,double y,double w,double h,double z=0)=>new List<T>{new T(P(x,y,z),P(x,y+h,z),P(x+w,y,z)),new T(P(x+w,y,z),P(x,y+h,z),P(x+w,y+h,z))};
 static double Area(IEnumerable<T> triangles)=>triangles.Sum(t=>Math.Abs((t.B-t.A).Cross(t.C-t.A).Z)/2);
 static List<T> Move(IEnumerable<T> triangles,V shift)=>triangles.Select(t=>new T(t.A+shift,t.B+shift,t.C+shift){N=t.N}).ToList();
 static List<T> ReadBodies(IEnumerable<MeshBody> bodies)
 {
  var result=new List<T>();
  foreach(var body in bodies)foreach(var face in body.Faces)
  {
   bool downward=face.Normal!=null?LayerSurfaceDirection.IsLower(face.Normal[2],true):face.NormalSamples!=null&&face.NormalSamples.Count>0&&face.NormalSamples.All(s=>LayerSurfaceDirection.IsLower(s[1][2],false));
   if(!downward)continue;
   foreach(var raw in face.Triangles){var v=raw.Select(p=>new V(p[0],p[1],p[2])).ToArray();var t=new T(v[0],v[1],v[2]);if(t.N.Z>0)t=new T(v[0],v[2],v[1]);result.Add(t);}
  }
  return result;
 }
 static bool Contains(T t,V p)
 {
  Func<V,V,double> cross=(a,b)=>(b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
  return cross(t.A,t.B)<=1e-10&&cross(t.B,t.C)<=1e-10&&cross(t.C,t.A)<=1e-10;
 }
 static void VerifyDepth(IList<T> input,GeneralLayerMesh.Result result,double tolerance=.1/304.8)
 {
  var top=new List<T>();
  foreach(var shell in result.Shells)foreach(var f in shell.Faces.Where(f=>!f.Paint))
  {
   V a=shell.Vertices[f.A],b=shell.Vertices[f.B],c=shell.Vertices[f.C];
   if((b-a).Cross(c-a).Z>1e-12)top.Add(new T(a,c,b));
  }
  var random=new Random(41231);double minX=input.Min(t=>t.MinX),maxX=input.Max(t=>t.MaxX),minY=input.Min(t=>t.MinY),maxY=input.Max(t=>t.MaxY);
  for(int n=0;n<1000;n++)
  {
   V point=P(minX+random.NextDouble()*(maxX-minX),minY+random.NextDouble()*(maxY-minY));
   var expected=input.Where(t=>Contains(t,point)).ToList();var actual=top.Where(t=>Contains(t,point)).ToList();
   Check(actual.Count<=1,"no duplicate layer projection "+n);
   Check((expected.Count==0)==(actual.Count==0),"independent footprint query "+n);
   if(expected.Count>0)Near(actual.Min(t=>t.Z(point.X,point.Y)),expected.Min(t=>t.Z(point.X,point.Y)),tolerance,"independent lowest-face query "+n);
  }
 }
 static bool Inside(LayerProfiles.Profile profile,V point)
 {
  bool inside=false;
  foreach(var loop in profile.Loops)for(int j=0;j<loop.Count;j++)
  {
   V a=loop[j],b=loop[(j+1)%loop.Count];
   if((a.Y>point.Y)!=(b.Y>point.Y)&&point.X<a.X+(point.Y-a.Y)*(b.X-a.X)/(b.Y-a.Y))inside=!inside;
  }
  return inside;
 }
 static void CheckProfiles(List<LayerProfiles.Profile> profiles,double thickness)
 {
  foreach(var p in profiles)
  {
   Near(p.Depth*Math.Abs(p.Normal.Z),thickness,1e-10,"extrusion normal thickness");
   Check(Inside(p,p.BottomSample),"paint sample on trimmed cap");
   var edges= p.Loops.SelectMany(loop=>loop.Select((a,i)=>Tuple.Create(a,loop[(i+1)%loop.Count]))).ToList();
   for(int i=0;i<edges.Count;i++)
   {
    V a=edges[i].Item1,b=edges[i].Item2;
    Check((b-a).Length>0,"nonempty edge");
    for(int j=i+1;j<edges.Count;j++)
    {
     V c=edges[j].Item1,d=edges[j].Item2;
     if((b-a).Cross(c-a).Z*(b-a).Cross(d-a).Z<0&&(d-c).Cross(a-c).Z*(d-c).Cross(b-c).Z<0)
      throw new Exception("crossed extrusion boundary");
    }
   }
   foreach(var t in p.Parts)
   {
    V point=(t.A+t.B+t.C)*(1.0/3);
    Check(Inside(p,point),"original triangle centroid in merged footprint");
   }
  }
 }
 static IEnumerable<LayerProfiles.Profile> ForceFallback(LayerProfiles.Profile profile,double thickness,double accuracy)
 {
  if(profile.Parts.Count==1){yield return profile;yield break;}
  foreach(var child in LayerProfiles.Split(profile,thickness,accuracy))
   foreach(var patch in LayerProfiles.Prepare(child,thickness,accuracy,.8/304.8))
    foreach(var leaf in ForceFallback(patch,thickness,accuracy))yield return leaf;
 }
 static void Main(string[] args)
 {
  // Long edges can bound a sub-millimetre altitude, even in a simple loop.
  var thin=new T(P(0,0),P(5,.107/304.8),P(5.07,0));
  var narrow=LayerProfiles.Build(GeneralLayerMesh.Build(new List<T>{thin},100/304.8,.1/304.8),100/304.8,.1/304.8).Single();
  var scaled=LayerProfiles.Prepare(narrow,100/304.8,.1/304.8,.8/304.8).Single();
  Check(scaled.MinEdge*304.8>20&&scaled.Gap*304.8<.11&&scaled.Scale>1,"long-edge thin triangle must scale");
  Near(scaled.Area,thin.Area,1e-10,"thin area");
  var plain=Rect(0,0,2,3);var layer=GeneralLayerMesh.Build(plain,.1,1e-4);
  Near(layer.ProjectedArea,6,1e-8,"2x3 footprint");Near(layer.Shells.Sum(s=>s.Volume),.6,1e-8,"0.1 volume");Near(layer.Shells.Sum(s=>s.PaintArea),6,1e-8,"paint excludes sides and top");
  var duplicate=plain.Concat(plain).ToList();Near(Area(GeneralLayerMesh.Envelope(duplicate,1e-8)),6,1e-7,"duplicate sheet counted once");
  var pit=Rect(0,0,4,4).Concat(Rect(1,1,2,2,-1)).ToList();
  var envelope=GeneralLayerMesh.Envelope(pit,1e-8);Near(Area(envelope),16,1e-7,"pit removes hidden top");
  Near(envelope.Where(t=>t.A.Z<-.5).Sum(t=>t.Area),4,1e-7,"pit floor preserved");
  var result=GeneralLayerMesh.Build(pit,.1,1e-4);Near(result.Shells.Sum(s=>s.Volume),1.6,1e-7,"step volumes no duplicate");Near(result.Shells.Sum(s=>s.PaintArea),16,1e-7,"step paint");
  var joined=Rect(0,0,2,2).Concat(Rect(2,0,2,1)).ToList();result=GeneralLayerMesh.Build(joined,.1,1e-4);
  Check(result.Shells.Count==1,"T junction closed into one shell");Near(result.Shells.Sum(s=>s.Volume),.6,1e-8,"T junction volume");
  var slopes=new List<T>{new T(P(0,0,0),P(0,2,0),P(1,0,-1)),new T(P(1,0,-1),P(0,2,0),P(1,2,-1)),new T(P(1,0,-1),P(1,2,-1),P(2,0,0)),new T(P(2,0,0),P(1,2,-1),P(2,2,0))};
  result=GeneralLayerMesh.Build(slopes,.1,1e-4);Check(result.MaxThicknessError<1e-8,"45 degree mitre normal thickness");Check(result.Shells.Count==1,"mitre continuous");
  Check(LayerProfiles.Build(result,.1,1e-4).Count==2,"two pitches extrude separately");
  var random=new Random(73125);
  for(int n=0;n<100;n++)
  {
   double x=random.NextDouble()*3,y=random.NextDouble()*3,w=.1+random.NextDouble(),h=.1+random.NextDouble();
   var data=Rect(0,0,5,5).Concat(Rect(x,y,w,h,-.2-random.NextDouble())).ToList();
   result=GeneralLayerMesh.Build(data,.01,1e-5);Near(result.ProjectedArea,25,1e-6,"moving pit footprint "+n);Near(result.Shells.Sum(s=>s.Volume),.25,1e-6,"moving pit volume "+n);
   Near(LayerProfiles.Build(result,.01,1e-5).SelectMany(pr=>LayerProfiles.Prepare(pr,.01,1e-5,.8/304.8)).Sum(pr=>pr.Area),25,1e-6,"pit profiles");
  }
  // Intersecting inclined sheets switch ownership along a line inside both triangles.
  var crossing=new List<T>{new T(P(0,0,0),P(0,2,0),P(2,0,-2)),new T(P(0,0,-2),P(0,2,-2),P(2,0,0))};
  envelope=GeneralLayerMesh.Envelope(crossing,1e-9);Near(Area(envelope),2,1e-7,"crossing planes clipped at intersection");
  foreach(var t in envelope){V p=(t.A+t.B+t.C)*(1.0/3);Near(p.Z,Math.Min(crossing[0].Z(p.X,p.Y),crossing[1].Z(p.X,p.Y)),1e-8,"envelope depth");}
  var ring=Rect(0,0,1,4).Concat(Rect(3,0,1,4)).Concat(Rect(1,0,2,1)).Concat(Rect(1,3,2,1)).ToList();
  result=GeneralLayerMesh.Build(ring,.1,1e-4);Near(result.ProjectedArea,12,1e-8,"hole footprint");Near(result.Shells.Sum(b=>b.PaintArea),12,1e-8,"hole paint");
  var hole=LayerProfiles.Build(result,.1,1e-4);Near(hole.Sum(x=>x.Area),12,1e-8,"hole retained in profiles");
  Check(!hole.Any(x=>Inside(x,P(2,2))),"opening not filled");
  var curved=new List<T>();
  for(int x=0;x<8;x++)for(int y=0;y<8;y++)
  {
   Func<int,int,V> vertex=(i,j)=>P(i*.25,j*.25,.01*i*j*.25*.25);
   curved.Add(new T(vertex(x,y),vertex(x,y+1),vertex(x+1,y)));
   curved.Add(new T(vertex(x+1,y),vertex(x,y+1),vertex(x+1,y+1)));
  }
  result=GeneralLayerMesh.Build(curved,.05,1e-4);Near(result.ProjectedArea,4,1e-7,"curved patch footprint");Check(result.MaxThicknessError<=5e-5,"curved patch normal thickness");
  Near(LayerProfiles.Build(result,.05,1e-4).Sum(x=>x.Area)*.05,result.Shells.Sum(x=>x.Volume),1e-6,"curved volume");
  if(args.Length>0)
  {
   MeshCapture capture;using(var file=File.OpenRead(args[0]))capture=(MeshCapture)new DataContractJsonSerializer(typeof(MeshCapture)).ReadObject(file);
   double requestedThickness=(capture.LayerThicknessMm??100)/304.8, requestedAccuracy=(capture.LayerAccuracyMm??.1)/304.8;
   var preferred=capture.Solids.Where(b=>b.Role=="union").ToList();
   if(preferred.Count==0)preferred=capture.Solids.Where(b=>b.Role=="source").ToList();
   var triangles=ReadBodies(preferred);
   if(capture.LayerTriangles!=null&&capture.LayerTriangles.Count>0)
   {
    triangles=capture.LayerTriangles.Select(v=>new T(new V(v[0][0],v[0][1],v[0][2]),new V(v[1][0],v[1][1],v[1][2]),new V(v[2][0],v[2][1],v[2][2])){N=new V(v[3][0],v[3][1],v[3][2])}).ToList();
    Console.WriteLine("Using captured native solver input: "+triangles.Count+" triangles.");
   }
   // Local coordinates avoid cancellation on large project coordinates.
   V anchor=triangles[0].A;if(capture.LayerTriangles==null||capture.LayerTriangles.Count==0)triangles=Move(triangles,anchor*(-1));
   result=GeneralLayerMesh.Build(triangles,requestedThickness,requestedAccuracy,Console.WriteLine);
   var profiles=LayerProfiles.Build(result,requestedThickness,requestedAccuracy);
   Console.WriteLine("Profiles "+profiles.Count+" short "+profiles.Count(x=>x.MinEdge*304.8<.8)+" min "+profiles.Min(x=>x.MinEdge)*304.8+" area "+profiles.Sum(x=>x.Area)*.3048*.3048);
   var ready=profiles.SelectMany(pr=>LayerProfiles.Prepare(pr,requestedThickness,requestedAccuracy,.8/304.8)).ToList();
   Console.WriteLine("Ready "+ready.Count+" gap "+ready.Min(pr=>pr.Gap)*304.8+" normalized "+ready.Min(pr=>pr.Gap*pr.Scale)*304.8+" max extent "+ready.Max(pr=>pr.Loops.SelectMany(r=>r).Max(v=>(v-pr.Loops[0][0]).Length)*pr.Scale)+" ft, min area mm2 "+ready.Min(pr=>pr.Area)*304.8*304.8);
   CheckProfiles(ready,requestedThickness);
   var leaves=ready.SelectMany(pr=>ForceFallback(pr,requestedThickness,requestedAccuracy)).ToList();
   Check(leaves.Count==result.EnvelopeTriangles,"fallback covers all triangles");
   Check(leaves.SelectMany(pr=>pr.Indices).Distinct().Count()==result.EnvelopeTriangles,"fallback unique ownership");
   Console.WriteLine("Fallback extent "+leaves.Max(pr=>(pr.Loops[0].Max(v=>(v-pr.Loops[0][0]).Length)+pr.Depth)*pr.Scale)+" ft");
   foreach(var pr in ready.Concat(leaves))
   {
    Check(pr.Gap*pr.Scale*304.8>=1.6,"normalized clearance");
    Check(pr.Scale>=1&&pr.Scale<=65536,"bounded scale");
   }
   Near(leaves.Sum(pr=>pr.Area),result.Shells.Sum(pr=>pr.PaintArea),result.Shells.Sum(pr=>pr.PaintArea)*1e-6,"fallback area");
   Console.WriteLine("Prepared area "+ready.Sum(pr=>pr.Area)*.3048*.3048+" volume "+ready.Sum(pr=>pr.Area)*requestedThickness*Math.Pow(.3048,3));
   Near(ready.Sum(pr=>pr.Area),result.Shells.Sum(pr=>pr.PaintArea),result.Shells.Sum(pr=>pr.PaintArea)*1e-6,"prepared paint");
   CheckProfiles(profiles,requestedThickness);
   Near(profiles.Sum(p=>p.Area*p.Depth*Math.Abs(p.Normal.Z)),result.Shells.Sum(x=>x.Volume),result.Shells.Sum(x=>x.Volume)*1e-6,"merged volume");
   Near(profiles.Sum(x=>x.Area),result.Shells.Sum(x=>x.PaintArea),result.Shells.Sum(x=>x.PaintArea)*1e-6,"merged paint");
   VerifyDepth(triangles,result,requestedAccuracy);
   Check(result.Shells.Count>0,"owner shifted-pit capture has closed layer");
   Check(result.MaxThicknessError<=requestedAccuracy/2,"owner normal thickness tolerance");
   Console.WriteLine("Area correction at seams: "+result.OmittedArea*.3048*.3048+" m2.");
   var sourceBodies=capture.Solids.Where(b=>b.Role=="source").ToList();
   if(sourceBodies.Count>1)
   {
    var rawParts=sourceBodies.Select(b=>ReadBodies(new[]{b})).ToList();
    V sourceAnchor=rawParts.First(part=>part.Count>0)[0].A;
    var parts=rawParts.Select(part=>Move(part,sourceAnchor*(-1))).ToList();
    for(int variant=0;variant<4;variant++)
    {
     V move=variant==0?P(0,0):variant==1?P(.1/.3048,0):variant==2?P(0,.05/.3048):P(-.1/.3048,-.1/.3048);
     var all=parts.SelectMany((part,i)=>i==1?Move(part,move):part).ToList();
     var moved=GeneralLayerMesh.Build(all,requestedThickness,requestedAccuracy);
     Check(moved.Shells.Count>0,"source bodies, moved pit "+variant);
     Near(LayerProfiles.Build(moved,requestedThickness,requestedAccuracy).SelectMany(pr=>LayerProfiles.Prepare(pr,requestedThickness,requestedAccuracy,.8/304.8)).Sum(x=>x.Area),moved.Shells.Sum(x=>x.PaintArea),moved.Shells.Sum(x=>x.PaintArea)*1e-6,"shifted paint");
     VerifyDepth(all,moved,requestedAccuracy);
     Console.WriteLine("SOURCE VARIANT "+variant+": "+moved.EnvelopeTriangles+" triangles / "+moved.Shells.Count+" closed shells; normal thickness error "+moved.MaxThicknessError*304.8+" mm.");
    }
   }
   Console.WriteLine("CAPTURE: "+triangles.Count+" input / "+result.EnvelopeTriangles+" envelope triangles; "+result.Shells.Count+" closed shells; footprint "+result.ProjectedArea*.3048*.3048+" m2; volume "+result.Shells.Sum(s=>s.Volume)*Math.Pow(.3048,3)+" m3; paint "+result.Shells.Sum(s=>s.PaintArea)*.3048*.3048+" m2; thickness error "+result.MaxThicknessError*304.8+" mm.");
  }
  Console.WriteLine("PASS: "+checks+" general envelope/layer checks. No native Revit execution.");
 }
}
