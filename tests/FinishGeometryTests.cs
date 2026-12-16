using System;
using System.Collections.Generic;
using System.Linq;
using ARV.Productivity;
internal static class FinishGeometryTests
{
    private static int count;
    private static FinishEdge E(double x,double y,double a,double b)=>new FinishEdge(new FinishPoint(x,y),new FinishPoint(a,b));
    private static void Check(bool value,string label){if(!value)throw new Exception(label);count++;}
    private static List<FinishEdge> Rectangle(double x,double y,double w,double h)=>new List<FinishEdge>{E(x,y,x+w,y),E(x+w,y,x+w,y+h),E(x+w,y+h,x,y+h),E(x,y+h,x,y)};
    public static void Main()
    {
        var room=Rectangle(0,0,10,6);var same=room.AsEnumerable().Reverse().Select(e=>new FinishEdge(e.B,e.A)).ToList();
        Check(FinishGeometryMath.Covered(room,same,.001)&&FinishGeometryMath.Covered(same,room,.001),"order and direction do not affect outline");
        var split=new List<FinishEdge>{E(0,0,4,0),E(4,0,10,0)};split.AddRange(room.Skip(1));
        Check(FinishGeometryMath.Covered(room,split,.001)&&FinishGeometryMath.Covered(split,room,.001),"segmented straight edge is equivalent");
        var moved=Rectangle(.1,0,10,6);Check(!FinishGeometryMath.Covered(room,moved,.001),"moved room contour differs");
        var sameArea=Rectangle(0,0,12,5);Check(!FinishGeometryMath.Covered(room,sameArea,.001),"equal area is not equal contour");
        var hole=new List<FinishEdge>(room);hole.AddRange(Rectangle(2,2,1,1));Check(!FinishGeometryMath.Covered(hole,room,.001),"hole removed is detected");
        Check(FinishGeometryMath.Covered(room,hole,.001)&&!FinishGeometryMath.Covered(hole,room,.001),"comparison must be bidirectional");
        Check(!FinishGeometryMath.Covered(new[]{E(0,0,10,0)},new[]{E(0,0,4,0),E(6,0,10,0)},.001),"matching ends cannot hide a middle gap");
        Check(FinishGeometryMath.Covered(new[]{E(0,0,4,0),E(6,0,10,0)},new[]{E(0,0,10,0)},.001),"plinth door gaps are allowed");
        Check(FinishGeometryMath.Covered(new[]{E(0,.0005,10,.0005)},new[]{E(0,0,10,0)},.001),"sub-tolerance difference accepted");
        Check(!FinishGeometryMath.Covered(new[]{E(0,.002,10,.002)},new[]{E(0,0,10,0)},.001),"over-tolerance difference rejected");
        Check(FinishGeometryMath.Covered(new[]{E(1,1,5,5)},new[]{E(0,0,3,3),E(3,3,7,7)},.001),"rotated wall and split boundary match");
        Check(!FinishGeometryMath.Covered(new[]{E(0,0,11,0)},new[]{E(0,0,10,0)},.001),"wall extends beyond boundary");
        Check(!FinishGeometryMath.Covered(new FinishEdge[0],room,.001),"empty contour cannot be current");
        Check(!FinishGeometryMath.Covered(room,new FinishEdge[0],.001),"missing target contour rejected");
        var arc=Enumerable.Range(0,100).Select(i=>E(Math.Cos(i*Math.PI/100),Math.Sin(i*Math.PI/100),Math.Cos((i+1)*Math.PI/100),Math.Sin((i+1)*Math.PI/100))).ToList();
        Check(FinishGeometryMath.Covered(arc,arc.AsEnumerable().Reverse().ToList(),.001),"flattened arcs retain orientation independence");
        Check(!FinishGeometryMath.Covered(arc,new[]{E(-1,0,1,0)},.001),"arc cannot match its chord");
        Check(!FinishGeometryMath.Covered(new[]{E(0,0,10,0)},new[]{E(0,0,4.999,0),E(5.004,0,10,0)},.001),"small gap missed by endpoints is detected");
        Console.WriteLine("PASS: "+count+" full-contour, tolerance, hole and plinth checks.");
    }
}
