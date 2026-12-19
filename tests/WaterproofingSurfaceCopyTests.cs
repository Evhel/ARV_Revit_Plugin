using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.Productivity;
namespace Autodesk.Revit.DB
{
 public class XYZ { public double X,Y,Z;public XYZ(double x,double y,double z){X=x;Y=y;Z=z;} }
 public class BoundingBoxUV{}
 public class Surface:IDisposable { public bool Disposed;public void Dispose(){Disposed=true;} }
 public class Face { public Surface Native=new Surface();public Surface GetSurface()=>Native; }
 public class PlanarFace:Face{}
 public class NurbsSurfaceData:IDisposable
 {
  public int DegreeU=3,DegreeV=1;public bool IsRational,ReverseOrientation,Valid=true,Disposed;
  public IList<double> KU=new[]{0.0,0,0,0,1,1,1,1},KV=new[]{0.0,0,1,1};
  public IList<XYZ> CP=Enumerable.Range(0,8).Select(i=>new XYZ(100+i,200+i*i,-30+i)).ToArray();
  public IList<double> W=new[]{1.0,2,3,4,5,6,7,8};
  public bool IsValid()=>Valid;public IList<double> GetKnotsU()=>KU;public IList<double> GetKnotsV()=>KV;public IList<XYZ> GetControlPoints()=>CP;public IList<double> GetWeights()=>W;
  public void Dispose(){Disposed=true;}
 }
 public static class ExportUtils
 {
  public static NurbsSurfaceData Next;public static Exception Failure;public static int Calls;
  public static NurbsSurfaceData GetNurbsSurfaceDataForSurface(Surface source){Calls++;if(Failure!=null)throw Failure;return Next;}
 }
 public class BRepBuilderSurfaceGeometry:IDisposable
 {
  public int DegreeU,DegreeV;public IList<double> U,V,Weights;public IList<XYZ> Points;public bool Reverse,Plane,Disposed;
  public static int Calls;public static Exception Failure;
  public static BRepBuilderSurfaceGeometry Create(Surface source,BoundingBoxUV box){Calls++;return new BRepBuilderSurfaceGeometry{Plane=true};}
  public static BRepBuilderSurfaceGeometry CreateNURBSSurface(int u,int v,IList<double> ku,IList<double> kv,IList<XYZ> points,bool reverse,BoundingBoxUV box)=>Make(u,v,ku,kv,points,null,reverse);
  public static BRepBuilderSurfaceGeometry CreateNURBSSurface(int u,int v,IList<double> ku,IList<double> kv,IList<XYZ> points,IList<double> weights,bool reverse,BoundingBoxUV box)=>Make(u,v,ku,kv,points,weights,reverse);
  static BRepBuilderSurfaceGeometry Make(int u,int v,IList<double> ku,IList<double> kv,IList<XYZ> points,IList<double> weights,bool reverse)
  {Calls++;if(Failure!=null)throw Failure;return new BRepBuilderSurfaceGeometry{DegreeU=u,DegreeV=v,U=ku.ToArray(),V=kv.ToArray(),Points=points.ToArray(),Weights=weights?.ToArray(),Reverse=reverse};}
  public void Dispose(){Disposed=true;}
 }
}
class SurfaceCopyTests
{
 static int checks;static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
 static void Main()
 {
  var plane=new PlanarFace();using(var copy=WaterproofingSurfaceCopy.Create(plane))Check(copy.Plane&&ExportUtils.Calls==0,"planar path preserved without NURBS conversion");
  Check(plane.Native.Disposed,"temporary native surface wrapper released");
  foreach(bool rational in new[]{false,true})foreach(bool reverse in new[]{false,true})
  {
   var data=new NurbsSurfaceData{IsRational=rational,ReverseOrientation=reverse};ExportUtils.Next=data;var source=new Face();
   using(var copy=WaterproofingSurfaceCopy.Create(source))
   {
    Check(copy.DegreeU==3&&copy.DegreeV==1&&copy.U.SequenceEqual(data.KU)&&copy.V.SequenceEqual(data.KV),"native degrees and full knot multiplicities retained");
    Check(copy.Points.SequenceEqual(data.CP)&&copy.Points[3].Z==-27,"native control points retained without projection or reordering");
    Check(rational?copy.Weights.SequenceEqual(data.W):copy.Weights==null,"rational weights retained; polynomial overload preserved");
    Check(copy.Reverse==reverse,"native surface orientation retained");
   }
   Check(data.Disposed&&source.Native.Disposed,"native NURBS metadata and surface wrapper released");
  }
  var invalid=new NurbsSurfaceData{Valid=false};ExportUtils.Next=invalid;var bad=new Face();int calls=BRepBuilderSurfaceGeometry.Calls;
  try{WaterproofingSurfaceCopy.Create(bad);throw new Exception("invalid data accepted");}catch(InvalidOperationException){Check(BRepBuilderSurfaceGeometry.Calls==calls,"invalid export never handed to BRepBuilder");}
  Check(invalid.Disposed&&bad.Native.Disposed,"invalid-data cleanup");
  var failedData=new NurbsSurfaceData();ExportUtils.Next=failedData;var failed=new Face();var failure=new Exception("native NURBS factory failed");BRepBuilderSurfaceGeometry.Failure=failure;
  try{WaterproofingSurfaceCopy.Create(failed);throw new Exception("failure hidden");}catch(Exception ex){Check(ReferenceEquals(ex,failure),"native BRep failure preserved");}
  Check(failedData.Disposed&&failed.Native.Disposed,"BRep-failure cleanup");BRepBuilderSurfaceGeometry.Failure=null;
  var exportFailed=new Face();ExportUtils.Failure=failure;
  try{WaterproofingSurfaceCopy.Create(exportFailed);throw new Exception("failure hidden");}catch(Exception ex){Check(ReferenceEquals(ex,failure)&&exportFailed.Native.Disposed,"native export failure preserved with cleanup");}
  Console.WriteLine("PASS: "+checks+" original NURBS data/orientation/copy/cleanup checks on API doubles. No native surface creation.");
 }
}
