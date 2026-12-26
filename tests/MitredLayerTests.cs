using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using ARV.Productivity;
using V=ARV.Productivity.GeneralLayerMesh.V;
[DataContract] class Capture{[DataMember]public List<Body> Solids{get;set;}}
[DataContract] class Body{[DataMember]public string Role{get;set;}[DataMember]public List<Face> Faces{get;set;}}
[DataContract] class Face{
 [DataMember]public double[] Normal{get;set;}
 [DataMember]public double Area{get;set;}
 [DataMember]public List<double[][]> NormalSamples{get;set;}
 [DataMember]public List<List<Curve>> EdgeLoops{get;set;}}
[DataContract] class Curve{[DataMember]public string Kind{get;set;}[DataMember]public double[][] Points{get;set;}}
class MitredLayerTests
{
 static V P(double[] a)=>new V(a[0],a[1],a[2]);
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
 static List<List<(V,V?)>> Ring(params V[] v)=>new List<List<(V,V?)>>{v.Select(p=>(p,(V?)null)).ToList()};
 static void Main(string[] args)
 {
  var flat=new V(0,0,-1);
  foreach(double d in new[]{.02,.1,.25})
  {
   var s=new MitredSkin(.0001);
   s.Add(flat,Ring(new V(0,0,0),new V(0,2,0),new V(1,2,0),new V(1,0,0)));
   s.Add(null,Ring(new V(1,0,0),new V(1,2,0),new V(2,2,-1),new V(2,0,-1)));
   s.Solve(d,.001);
   Check(s.Boundary.Count==6,"no internal wall");
   Check(Math.Abs(s.Bottom[2].Z+d)<1e-10,"common elevation");
   Check(Math.Abs(s.Bottom[2].X-(1-(Math.Sqrt(2)-1)*d))<1e-10,"45 degree joint");
  }
  if(args.Length>0)
  {
   Capture data;using(var file=File.OpenRead(args[0]))data=(Capture)new DataContractJsonSerializer(typeof(Capture)).ReadObject(file);
   var union=data.Solids.Single(b=>b.Role=="union");
   foreach(double depth in new[]{50,100,150})
   {
    var s=new MitredSkin(.1/304.8);double area=0;
    foreach(var f in union.Faces)
    {
     if(f.Normal!=null?f.Normal[2]>=-1e-8:!f.NormalSamples.All(n=>n[1][2]<-.002))continue;
     area+=f.Area;
     var rings=new List<List<(V,V?)>>();
     foreach(var loop in f.EdgeLoops)
     {
      var ring=new List<(V,V?)>();
      foreach(var edge in loop)
      {
       var pts=edge.Points;
       ring.Add((P(pts[0]),edge.Kind=="Arc"?(V?)P(pts[pts.Length/2]):null));
      }
      rings.Add(ring);
     }
     s.Add(f.Normal==null?(V?)null:P(f.Normal),rings);
    }
    int before=s.Faces.Count;
    s.Solve(depth/304.8,.8/304.8);
    Console.WriteLine("Faces "+before+" -> "+s.Faces.Count+"; external edges "+s.Boundary.Count+"; max correction mm "+s.MaxCorrection*304.8+"; source m2 "+area*.3048*.3048+"; top m2 "+s.Area(false)*.3048*.3048+"; bottom m2 "+s.Area(true)*.3048*.3048);
    Check(Math.Abs(s.Area(false)-area)<area*1e-6,"source area preserved");
    foreach(var patch in s.Faces)
    foreach(var e in patch.Rings.SelectMany(r=>r))
     Check(Math.Abs((s.Bottom[e.A]-s.Top[e.A]).Dot(patch.N)*304.8-depth)<1e-5,"normal thickness");
    Check(s.Boundary.GroupBy(e=>e.A).All(g=>g.Count()==1&&s.Boundary.Count(e=>e.B==g.Key)==1),"closed boundary");
   }
  }
  Console.WriteLine("PASS: mitred skin tests, no native Revit");
 }
}
