using System;
using ARV.Productivity;
using V=ARV.Productivity.GeneralLayerMesh.V;
using T=ARV.Productivity.GeneralLayerMesh.Triangle;
class LayerSurfaceDirectionTests
{
 static int checks;
 static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
 static void Main()
 {
  foreach(double z in new[]{-0.00023488848739627364,-3.408801055729293e-05,-5.188040878855562e-05,-9.19765697318983e-06})
  {
   Check(!LayerSurfaceDirection.IsLower(z,false),"captured ruled side is not a lower patch");
   Check(z< -1e-8,"old cross-product rule would include it");
  }
  foreach(double z in new[]{-1.0,-0.707106781186548,-0.01})
  {Check(LayerSurfaceDirection.IsLower(z,true),"native planar bottom");Check(LayerSurfaceDirection.IsLower(z,false),"native curved bottom");}
  foreach(double z in new[]{0.0,1e-14,-1e-14,.7,1.0})
  {Check(!LayerSurfaceDirection.IsLower(z,true),"planar side or top");Check(!LayerSurfaceDirection.IsLower(z,false),"curved side or top");}
  Check(LayerSurfaceDirection.IsLower(-.0001,true),"do not silently discard genuinely steep planar bottom");
  foreach(double invalid in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity})
  {bool rejected=false;try{LayerSurfaceDirection.IsLower(invalid,false);}catch(ArgumentException){rejected=true;}Check(rejected,"invalid native normal rejected");}
  var unstable=new T(new V(0,0,0),new V(1,0,0),new V(.00001,.000000001,.00001));
  Check(Math.Abs(unstable.N.Z)<.001,"numerically near-vertical facet reproduces old depth rejection");
  var stable=LayerSurfaceDirection.OnNativePlane(unstable,new V(0,0,-1),new V(0,0,0),.0001);
  Check(stable.N.Z==-1&&stable.A.Z==0&&stable.B.Z==0&&stable.C.Z==0,"native horizontal support restored");
  Check(stable.N.Dot((stable.B-stable.A).Cross(stable.C-stable.A))>0,"outward winding preserved");
  bool outside=false;try{LayerSurfaceDirection.OnNativePlane(unstable,new V(0,0,-1),new V(0,0,1),.0001);}catch(InvalidOperationException){outside=true;}
  Check(outside,"repair beyond declared tolerance rejected");
  Console.WriteLine("PASS: "+checks+" native surface-direction checks, including captured ruled side normals; no native Revit execution.");
 }
}
