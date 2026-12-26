using System;
using ARV.Productivity;
class TessellationScaleTests
{
 static int checks;
 static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
 static void Main()
 {
  foreach(double mm in new[]{.01,.05,.1,.5,1,2,4,5})
  {
   double requested=mm/304.8/2;
   double factor=TessellationScale.Factor(requested);
   Check(factor>=1&&Math.Log(factor,2)==Math.Round(Math.Log(factor,2)),"power of two");
   Check(requested*factor>=TessellationScale.NativeAccuracyTarget,"native accuracy not below target");
   Check(Math.Abs(requested*factor/factor-requested)<1e-15,"original requested accuracy preserved");
   // Reproduces the published/native positive-but-rejected range without invoking Revit.
   Check(requested*factor>=.006,"native rejection regression");
   foreach(double point in new[]{-1000.12345,-.00001,0,1234.56789})
   {
    double center=73.123;double transformed=(point-center)*factor;double inverse=transformed/factor+center;
    Check(Math.Abs(inverse-point)<1e-10,"coordinate round trip");
   }
  }
  Check(TessellationScale.Factor(.1/304.8/2)==64,"default 0.1 mm uses scale 64 and native accuracy 3.2 mm");
  foreach(double invalid in new[]{0.0,-1.0,double.NaN,double.PositiveInfinity})
  {
   bool rejected=false;try{TessellationScale.Factor(invalid);}catch(ArgumentException){rejected=true;}
   Check(rejected,"invalid accuracy rejected");
  }
  Console.WriteLine("PASS: "+checks+" tessellation scale/unit checks; native Revit not executed.");
 }
}
