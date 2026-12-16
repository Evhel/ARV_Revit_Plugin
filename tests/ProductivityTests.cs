using System;
using System.Collections.Generic;
using System.Linq;
using ARV.Productivity;
internal static class ProductivityTests
{
    private static int passed;
    private static void Check(bool condition,string name){if(!condition)throw new Exception(name);passed++;}
    public static void Main()
    {
        // A room with floor and several ceilings must use the first surface above its actual base.
        Check(Math.Abs(ToolMath.RequiredHeight(new[]{-10d,0,12,8,11},2)-6)<1e-10,"nearest overhead, unsorted surfaces");
        Check(Math.Abs(ToolMath.RequiredHeight(new[]{3d,3.000001,13},3)-10)<1e-10,"floor surface is not a ceiling");
        bool failed=false;try{ToolMath.RequiredHeight(new[]{0d,2,3},4);}catch(InvalidOperationException){failed=true;}Check(failed,"no overhead is reported, not guessed");
        // Removing duplicates must keep the smallest ID in EVERY independent group, even for unsorted input.
        var ids=ToolMath.DeleteCandidates(new[]{new[]{33,11,22},new[]{6,4},new[]{100}});
        Check(ids.SequenceEqual(new[]{22,33,6}),"preserve one survivor per group");
        Check(!ids.Contains(11)&&!ids.Contains(4)&&!ids.Contains(100),"survivors cannot be deletion candidates");
        Check(ToolMath.Prefix("КЖ-01",3)=="КЖ-","Cyrillic prefix");Check(ToolMath.Prefix("А",3)=="А","short values stay whole");Check(ToolMath.Prefix("",3)=="","empty values");Check(ToolMath.Prefix("ABCD",0)=="ABCD","zero disables prefix");
        var palette=Enumerable.Range(0,64).Select(i=>BitConverter.ToString(ToolMath.Color(i))).ToList();Check(palette.Distinct().Count()==64,"64 different colors");Check(palette[5]==BitConverter.ToString(ToolMath.Color(5)),"stable color on repeated creation");
        var refreshed=Enumerable.Range(0,256).Select(i=>BitConverter.ToString(ToolMath.Color(i,1))).ToList();
        Check(refreshed.Distinct().Count()==256,"refreshed contrast palette has unique colors");
        Check(Enumerable.Range(0,256).All(i=>!ToolMath.Color(i,0).SequenceEqual(ToolMath.Color(i,1))),"refresh changes each assigned contrast color");
        Check(Enumerable.Range(0,256).All(i=>!ToolMath.Color(i,1).SequenceEqual(ToolMath.Color(i,2))),"second refresh also changes colors");
        Check(Enumerable.Range(0,256).All(i=>ToolMath.Color(i,1).Max()-ToolMath.Color(i,1).Min()>140),"refreshed colors retain saturation");
        Check(ToolMath.Fits(20,5,95,95,20,5,95,95),"fits precisely within sheet margins");
        Check(!ToolMath.Fits(19,5,95,95,20,5,95,95),"left paper margin protected");Check(!ToolMath.Fits(20,4,95,95,20,5,95,95),"bottom paper margin protected");Check(!ToolMath.Fits(20,5,96,95,20,5,95,95),"right paper margin protected");Check(!ToolMath.Fits(20,5,95,96,20,5,95,95),"top paper margin protected");
        // A long L-shaped room: use distance to the visual corner, without mixing signed x/y scores.
        Check(ToolMath.DistanceSquared(9,1,10,0)<ToolMath.DistanceSquared(1,8,10,0),"lower right visual corner");
        Check(ToolMath.DistanceSquared(-9,1,-10,0)<ToolMath.DistanceSquared(-1,8,-10,0),"lower left visual corner");
        Check(ToolMath.Coordinate(100/304.8)==ToolMath.Coordinate(100.001/304.8),"sub-tolerance geometry noise");Check(ToolMath.Coordinate(100/304.8)!=ToolMath.Coordinate(100.1/304.8),"different positions are not duplicates");
        Check(ToolMath.CompareValues("2","10")<0,"numeric values ordered numerically");Check(ToolMath.CompareValues("10","23")<0,"numeric order next");Check(ToolMath.CompareValues("10","1a")<0&&ToolMath.CompareValues("1a","2")>0,"mixed sorting is transitive");
        Check(ToolMath.CompareValues("2,5","10")<0,"decimal comma order");
        var anchors=new[]{new byte[]{0,0,0},new byte[]{200,100,50}};
        Check(ToolMath.Gradient(0,3,anchors).SequenceEqual(anchors[0]),"gradient first boundary");Check(ToolMath.Gradient(2,3,anchors).SequenceEqual(anchors[1]),"gradient last boundary");Check(ToolMath.Gradient(1,3,anchors).SequenceEqual(new byte[]{100,50,25}),"two color midpoint");
        var three=new[]{new byte[]{0,0,0},new byte[]{255,0,128},new byte[]{255,255,0}};Check(ToolMath.Gradient(2,5,three).SequenceEqual(three[1]),"three color center boundary");Check(ToolMath.Gradient(0,1,three).SequenceEqual(three[0]),"single value gradient");
        Check(ToolMath.ColorFilterName("Марка","Стены","2")=="_ARV_p_Марка_Стены_2","parameter filter naming");Check(ToolMath.HostFilterName("АР_План","2",true)=="_ARV_rh_Вид АР_План_2_Основа","host filter naming");Check(ToolMath.HostFilterName("АР_План","2",false).EndsWith("_Арм"),"rebar filter suffix");Check(!ToolMath.FilterToken("A/B:C").Contains(":"),"unsupported filter name characters escaped");
        Check(ToolMath.SegmentCount(1,.3)==4,"curved sections cover whole arc");Check(ToolMath.SegmentCount(1,1)==1,"exact arc step");Check(ToolMath.Rotate(new[]{1,2,3,4},1).SequenceEqual(new[]{2,3,4,1}),"clockwise start offset");Check(ToolMath.Rotate(new[]{1,2,3},4).SequenceEqual(new[]{2,3,1}),"start offset wraps");
        bool integerRejected=false;try{ToolMath.Whole(1.2);}catch(ArgumentException){integerRejected=true;}Check(integerRejected,"fractional section numbers rejected");
        var frame=new ToolMath.Rect(20,5,200,150);var occupied=new List<ToolMath.Rect>{new ToolMath.Rect(20,100,80,150),new ToolMath.Rect(85,100,145,150)};
        var packed=ToolMath.Pack(50,40,frame,occupied,5);Check(!occupied.Any(r=>r.Intersects(packed,5)),"packing avoids existing viewports with labels");Check(packed.Left>=20&&packed.Bottom>=5,"packing respects paper margins");
        occupied.Add(packed);var next=ToolMath.Pack(90,40,frame,occupied,5);Check(!occupied.Any(r=>r.Intersects(next,5)),"packing finds next free row");
        bool full=false;try{ToolMath.Pack(190,160,frame,occupied,5);}catch(InvalidOperationException){full=true;}Check(full,"no placement outside sheet on overflow");
        Check(!new ToolMath.Rect(0,0,10,10).Intersects(new ToolMath.Rect(15,0,25,10),5),"exact requested gap allowed");Check(new ToolMath.Rect(0,0,10,10).Intersects(new ToolMath.Rect(14,0,24,10),5),"insufficient gap rejected");
        var finishValues=ToolMath.FinishValues(new[]{"10","2","101","2",null,"","А","а"});
        Check(finishValues.SequenceEqual(new[]{"2","10","101","А"}),"finish values share colors across duplicate/case variants and exclude blank");
        Check(!ToolMath.FinishValues(new[]{null,""," ","\t\r\n"}).Any(),"blank and whitespace finish values create no filter groups");
        Check(!ToolMath.FinishValues(new string[0]).Any(),"empty finish view does not fabricate groups");
        Console.WriteLine("PASS: "+passed+" productivity behavior checks.");
    }
}
