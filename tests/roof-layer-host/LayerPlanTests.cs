using System;
using System.Linq;
using ARV.RoofLayerHost;
class Tests
{
 static int count;const double Mm=1.0/304.8;
 static void Check(bool success,string label){if(!success)throw new Exception(label);count++;}
 static void Reject(Action action,string label){try{action();throw new Exception("Expected rejection: "+label);}catch(InvalidOperationException){count++;}}
 static void Main()
 {
  var widths=new[]{100*Mm,10*Mm,0,100*Mm};var snapshot=widths.ToArray();
  var top=LayerPlan.Create(widths,0);Check(top.Before==0,"top has no above volume");Check(Math.Abs(top.Through/Mm-100)<1e-10,"top depth 100");Check(Math.Abs(top.Total/Mm-210)<1e-10,"total 210");
  var lower=LayerPlan.Create(widths,3);Check(Math.Abs(lower.Before/Mm-110)<1e-10,"lower begins at 110");Check(Math.Abs(lower.Through/Mm-210)<1e-10,"lower ends at 210");Check(Math.Abs(lower.Width/Mm-100)<1e-10,"lower width 100");
  var middle=LayerPlan.Create(widths,1);Check(Math.Abs(middle.Before/Mm-100)<1e-10&&Math.Abs(middle.Through/Mm-110)<1e-10,"middle selects by index, not repeated name");
  Reject(()=>LayerPlan.Create(widths,2),"zero membrane");Reject(()=>LayerPlan.Create(widths,-1),"negative index");Reject(()=>LayerPlan.Create(widths,4),"index beyond end");
  Reject(()=>LayerPlan.Create(new double[0],0),"empty composition");Reject(()=>LayerPlan.Create(null,0),"missing composition");
  foreach(double bad in new[]{double.NaN,double.PositiveInfinity,-1.0})Reject(()=>LayerPlan.Create(new[]{bad,100*Mm},1),"invalid layer width");
  var afterMembrane=LayerPlan.Create(new[]{0,100*Mm},1);Check(afterMembrane.Before==0,"membrane contributes no offset");
  Check(widths.SequenceEqual(snapshot),"input unchanged");
  LayerPlan.CheckVolume(10,10);count++;LayerPlan.CheckVolume(10.0009,10);count++;
  Reject(()=>LayerPlan.CheckVolume(10.002,10),"material volume mismatch");Reject(()=>LayerPlan.CheckVolume(210,100),"full roof must not pass as selected layer");
  foreach(double bad in new[]{0.0,-1.0,double.NaN,double.PositiveInfinity})Reject(()=>LayerPlan.CheckVolume(bad,-1),"no positive body");
  LayerPlan.CheckVolume(12,-1);count++;
  Console.WriteLine("PASS: "+count+" actual layer-boundary/volume checks. No native geometry execution.");
 }
}
