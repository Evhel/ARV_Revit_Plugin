using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.LayerFlag;
using ARV.Productivity;
class Revision128Tests
{
    static int count;
    static void Check(bool condition){count++;if(!condition)throw new Exception("Revision 1.28 check "+count+" failed");}
    static PlanEdge[] Outline(params double[] xy){var result=new List<PlanEdge>();for(int i=0;i<xy.Length;i+=2){int j=(i+2)%xy.Length;result.Add(new PlanEdge(xy[i],xy[i+1],xy[j],xy[j+1]));}return result.ToArray();}
    static Element Body(double min,double max,double half=0.5)
    {return new Element{Geometry=new GeometryElement{new Solid{Volume=10,HalfFraction=half,Faces=new List<Face>{new Face{Points=new List<XYZ>{new XYZ(0,0,min),new XYZ(1,1,max)}}}}}};}
    static void Main()
    {
        var doc=new Document();FlagFamily.EnsureLoaded(doc);Check(doc.Families.Count==2&&doc.Transactions==1);Check(doc.Loads.All(p=>p.StartsWith(@"C:\ProgramData\Autodesk\Revit\Addins\2022\ARV\Families\",StringComparison.Ordinal)));
        FlagFamily.EnsureLoaded(doc);Check(doc.Transactions==1&&doc.Loads.Count==2);
        var partial=new Document();partial.Families.Add(new Family{Name=FlagTextFormat.NormalFamily});FlagFamily.EnsureLoaded(partial);Check(partial.Loads.Count==1&&partial.Loads[0].EndsWith("ARV_Флажок_0.85.rfa"));
        FixtureFiles.Available=false;var missing=new Document();bool failed=false;try{FlagFamily.EnsureLoaded(missing);}catch(InvalidOperationException){failed=true;}Check(failed&&missing.Transactions==0&&missing.Families.Count==0);FixtureFiles.Available=true;
        var rejected=new Document{RejectName=FlagTextFormat.CompactFamily};failed=false;try{FlagFamily.EnsureLoaded(rejected);}catch(InvalidOperationException){failed=true;}Check(failed&&rejected.Families.Count==0);
        var view=new View();Check(FlagCutVisibility.IsCut(Body(-1,1),view));Check(!FlagCutVisibility.IsCut(Body(1,2),view));Check(!FlagCutVisibility.IsCut(Body(-2,-1),view));Check(!FlagCutVisibility.IsCut(Body(0,1),view));Check(!FlagCutVisibility.IsCut(Body(-1,0),view));Check(!FlagCutVisibility.IsCut(Body(-1,1,0),view));Check(!FlagCutVisibility.IsCut(Body(-1,1,1),view));
        Check(!FlagCutVisibility.IsCut(new Element{FailGeometry=true},view));
        var nested=new Element{Geometry=new GeometryElement{new GeometryInstance{Geometry=Body(-1,1).Geometry}}};Check(FlagCutVisibility.IsCut(nested,view));
        var disconnected=new Element{Geometry=new GeometryElement{Body(-2,-1).Geometry[0],Body(1,2).Geometry[0]}};Check(!FlagCutVisibility.IsCut(disconnected,view));
        var rectangle=Outline(0,0,6,0,6,4,0,4);var spans=MasonryPlanIntervals.At(rectangle,1);Check(spans.Count==1&&spans[0][0]==0&&spans[0][1]==6);Check(MasonryPlanIntervals.At(rectangle,4).Count==0);
        var l=Outline(0,0,6,0,6,2,2,2,2,4,0,4);Check(MasonryPlanIntervals.At(l,3).Single()[1]==2);Check(MasonryPlanIntervals.At(l,1).Single()[1]==6);
        var hole=Outline(2,1,4,1,4,3,2,3);var cut=MasonryPlanIntervals.At(rectangle.Concat(hole),2);Check(cut.Count==2&&cut[0][1]==2&&cut[1][0]==4);Check(MasonryPlanIntervals.At(rectangle.Concat(hole),.5).Single()[1]==6);
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");var format=new AreaFixture();var room=new Room();
        format.SetRoomParameterWithAreas(room,"description","area",new List<MaterialArea>{new MaterialArea{MaterialName="Краска",Area=100},new MaterialArea{MaterialName="Плитка",Area=200}});
        Check(room.Values["description"]=="1. Краска\r\n2. Плитка");Check(room.Values["area"]=="9,29\r\n18,58");
        Check(format.FormatAreaListOrdered(new Dictionary<string,double>{{"Краска",100},{"Плитка",200}},new List<string>{"Краска","Плитка"})=="9,29\r\n18,58");
        format.SetRoomParameterWithAreas(room,"description","area",new List<MaterialArea>());Check(room.Values["area"]==""&&room.Values["description"]=="");
        var boundary=new[]{new RoomTagPoint(0,0),new RoomTagPoint(10,0),new RoomTagPoint(10,8),new RoomTagPoint(0,8)};
        Func<double,double,bool> inside=(x,y)=>x>0&&x<10&&y>0&&y<8;
        foreach(bool rightCorner in new[]{false,true})foreach(bool topCorner in new[]{false,true})
        {var point=RoomTagCornerPlacement.Choose(boundary,1,2,rightCorner,topCorner,inside);Check(point.X==(rightCorner?9:1)&&point.Y==(topCorner?6:2));}
        var large=RoomTagCornerPlacement.Choose(boundary,6,2,true,false,inside);Check(large.X==4&&large.Y==2);
        failed=false;try{RoomTagCornerPlacement.Choose(boundary,11,2,true,false,inside);}catch(InvalidOperationException){failed=true;}Check(failed);
        Console.WriteLine("PASS: "+count+" actual loader, cut-plane, area-formatting and concave/hole interval checks against API doubles. No Revit execution.");
    }
}
