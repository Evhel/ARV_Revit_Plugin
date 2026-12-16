using System;
using System.Collections.Generic;
using ARV.RoofLayerHost;
using Autodesk.Revit.DB;
namespace Autodesk.Revit.DB
{
 public class XYZ
 {
  public double X,Y,Z;public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
  public static XYZ BasisX=>new XYZ(1,0,0);public static XYZ BasisY=>new XYZ(0,1,0);public static XYZ BasisZ=>new XYZ(0,0,1);
  public static XYZ operator +(XYZ a,XYZ b)=>new XYZ(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
  public static XYZ operator -(XYZ a,XYZ b)=>new XYZ(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
  public double GetLength()=>Math.Sqrt(X*X+Y*Y+Z*Z);public double DistanceTo(XYZ p)=>(this-p).GetLength();
 }
 public class ElementId{}
 public class Transform{public XYZ Origin,BasisX=XYZ.BasisX,BasisY=XYZ.BasisY,BasisZ=XYZ.BasisZ;}
 public class FamilyInstance
 {
  public ElementId Id=new ElementId();public Transform Transform;public Transform GetTransform()=>Transform;
 }
 public class Document
 {
  public FamilyInstance Instance;public int Moves,Regenerations;public bool BlockMovement,RotateDuringMove;
  public void Regenerate(){Regenerations++;}
 }
 public static class ElementTransformUtils
 {
  public static void MoveElement(Document doc,ElementId id,XYZ delta)
  {
   doc.Moves++;if(!doc.BlockMovement)doc.Instance.Transform.Origin=doc.Instance.Transform.Origin+delta;
   if(doc.RotateDuringMove)doc.Instance.Transform.BasisX=XYZ.BasisY;
  }
 }
}
class PlacementTests
{
 static int checks;
 static void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
 static Document Doc(XYZ origin)=>new Document{Instance=new FamilyInstance{Transform=new Transform{Origin=origin}}};
 static void Reject(Action action,string label){try{action();throw new Exception("Expected rejection: "+label);}catch(InvalidOperationException){checks++;}}
 static void Main()
 {
  var expected=new XYZ(-182.5,-73.25,-32.8);
  foreach(double extraZ in new[]{-32.5,130.9,0.0,42.0})
  {
   var doc=Doc(expected+new XYZ(0,0,extraZ));var delta=Placement.Align(doc,doc.Instance,expected);
   Check(doc.Instance.GetTransform().Origin.DistanceTo(expected)<1e-10,"absolute origin reached");
   Check(Math.Abs(delta.Z+extraZ)<1e-10,"measured offset, no assumed level sign");
   Check(doc.Moves==(extraZ==0?0:1),"move only when required");
   Check(doc.Regenerations==doc.Moves,"regenerate after correction");
  }
  var shifted=Doc(expected+new XYZ(8,-5,13));var shift=Placement.Align(shifted,shifted.Instance,expected);
  Check(shifted.Instance.Transform.Origin.DistanceTo(expected)<1e-10&&shift.X==-8&&shift.Y==5&&shift.Z==-13,"all axes accounted for");
  var pinned=Doc(new XYZ(1,2,3));pinned.BlockMovement=true;Reject(()=>Placement.Align(pinned,pinned.Instance,expected),"failed movement not accepted");
  var rotated=Doc(expected);rotated.Instance.Transform.BasisX=XYZ.BasisY;
  Reject(()=>Placement.Align(rotated,rotated.Instance,expected),"rotation not silently changed");Check(rotated.Moves==0,"rotation detected before mutation");
  var reflected=Doc(expected);reflected.Instance.Transform.BasisZ=new XYZ(0,0,-1);Reject(()=>Placement.Align(reflected,reflected.Instance,expected),"mirror rejected");
  var disturbed=Doc(new XYZ(1,2,3));disturbed.RotateDuringMove=true;Reject(()=>Placement.Align(disturbed,disturbed.Instance,expected),"orientation rechecked after move");
  var tiny=Doc(expected+new XYZ(0,0,1e-9));Placement.Align(tiny,tiny.Instance,expected);Check(tiny.Moves==0,"no sub-tolerance correction");
  Console.WriteLine("PASS: "+checks+" actual placement checks on API doubles. No native Revit execution.");
 }
}
