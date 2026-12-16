using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ARV.Productivity;
internal static class WallFinishTests
{
    private static int count;
    private static void Check(bool value,string label){if(!value)throw new Exception(label);count++;}
    private static void Bad(Action action,string label){try{action();}catch(ArgumentException){count++;return;}throw new Exception(label);}
    public static void Main()
    {
        var o=new WallFinishOptions();Check(o.AllRooms&&o.ByRoomHeight&&o.Join&&o.ByTypeParameter&&o.ByThickness&&o.GroupRooms,"defaults");
        Check(o.MaxThicknessMm==100&&!o.RoomBounding,"thickness/bounding defaults");Check(o.RoomParameterName=="Номер"&&o.WallParameterName=="ADSK_Группирование"&&o.GroupParameterName=="Отделка стен","parameter defaults");
        Check(WallFinishOptions.Number("12,5","test")==12.5,"comma");Check(WallFinishOptions.Number("-7.25","test")==-7.25,"decimal");
        Bad(()=>WallFinishOptions.Number("NaN","test"),"NaN");Bad(()=>WallFinishOptions.Number("Infinity","test"),"infinity");
        Bad(()=>new WallFinishOptions{ByRoomHeight=false,HeightMm=0}.Validate(),"zero height");Bad(()=>new WallFinishOptions{OffsetMm=-10001}.Validate(),"offset");Bad(()=>new WallFinishOptions{MaxThicknessMm=-1}.Validate(),"thickness");
        new WallFinishOptions{ByRoomHeight=true,HeightMm=-1,ByThickness=false,MaxThicknessMm=-1}.Validate();count++;
        Check(WallFinishOptions.RuleKey("a","bc")!=WallFinishOptions.RuleKey("ab","c"),"unambiguous keys");
        o.Rules.Add(new WallFinishRule{GroupKey="S:Сухие",BaseKey="base",FinishUid="paint"});o.Rules.Add(new WallFinishRule{GroupKey="S:Мокрые",BaseKey="base",FinishUid="tile",Boundary=false});
        var copy=WallFinishOptions.Deserialize(WallFinishOptions.Serialize(o));Check(copy.Rules.Count==2&&copy.Rules[1].FinishUid=="tile"&&!copy.Rules[1].Boundary,"rule roundtrip");Check(copy.Join&&copy.GroupParameterName==o.GroupParameterName,"options roundtrip");
        var partial=WallFinishOptions.Deserialize("{\"OffsetMm\":50}");Check(partial.AllRooms&&partial.MaxThicknessMm==100&&partial.HeightMm==2700&&partial.OffsetMm==50,"missing fields keep defaults");
        var catalog=new WallFinishCatalog();catalog.RoomParameters.Add(new WFParameter{Key="new",Name="Отделка стен"});
        Check(WallFinishCatalog.Parameter(catalog.RoomParameters,"deleted","Отделка стен").Key=="new","parameter name fallback");Check(WallFinishCatalog.Parameter(catalog.RoomParameters,"none","none")==null,"missing parameter");
        catalog.RoomParameters.Add(new WFParameter{Key="duplicate",Name="Отделка стен"});Check(WallFinishCatalog.Parameter(catalog.RoomParameters,"","Отделка стен")==null,"ambiguous name refused");Check(WallFinishCatalog.Parameter(catalog.RoomParameters,"new","Отделка стен").Key=="new","key disambiguates");
        catalog.WallTypes.Add(new WFWallType{Uid="thin",WidthMm=20,Values=new Dictionary<string,WFValue>{{"group",new WFValue{Key="S:Finish",Text="Finish"}}}});
        catalog.WallTypes.Add(new WFWallType{Uid="limit",WidthMm=100,Values=new Dictionary<string,WFValue>{{"group",new WFValue{Key="S:Finish",Text="Finish"}}}});
        catalog.WallTypes.Add(new WFWallType{Uid="thick",WidthMm=120,Values=new Dictionary<string,WFValue>{{"group",new WFValue{Key="S:Base",Text="Base"}}}});
        o.TypeParameterKey="group";Check(catalog.FinishTypes(o).Count()==2,"inclusive 100 mm limit");o.ByThickness=false;Check(catalog.FinishTypes(o).Count()==3,"disabled thickness");
        o.TypeValueKey="S:Finish";Check(catalog.FinishTypes(o).Count()==2,"parameter filter");o.TypeValueKey="S:Missing";Check(!catalog.FinishTypes(o).Any(),"unmatched parameter");o.ByTypeParameter=false;Check(catalog.FinishTypes(o).Count()==3,"disabled parameter");
        catalog.Rooms.Add(new WFRoom{Uid="r1",LevelUid="L1",Values=new Dictionary<string,WFValue>{{"finish",new WFValue{Key="S:Dry",Text="Dry"}}}});catalog.Rooms.Add(new WFRoom{Uid="r2",LevelUid="L2"});
        o.AllRooms=true;Check(catalog.SelectedRooms(o).Count()==2,"all rooms");o.AllRooms=false;o.LevelUid="L1";Check(catalog.SelectedRooms(o).Single().Uid=="r1","level scope");
        o.GroupRooms=true;o.GroupParameterKey="finish";Check(WallFinishCatalog.GroupKey(catalog.Rooms[0],o)=="S:Dry","room grouping");Check(WallFinishCatalog.GroupKey(catalog.Rooms[1],o)=="M:","missing parameter distinct");o.GroupRooms=false;Check(WallFinishCatalog.GroupKey(catalog.Rooms[0],o)=="*","ungrouped");
        o.Scope=2;catalog.SelectedRoomUids.Add("r2");Check(catalog.SelectedRooms(o).Single().Uid=="r2","selected rooms only");
        catalog.SelectedRoomUids.Clear();Check(catalog.SelectedRooms(o).Count()==2,"empty preselection offers all groups before selection");
        o.Scope=3;catalog.ActiveRoomUids.Add("r1");Check(catalog.SelectedRooms(o).Single().Uid=="r1","active view scope");
        Check(FinishSettingsSet.Default("Plinth").HeightMm==100&&!FinishSettingsSet.Default("Plinth").ByRoomHeight&&!FinishSettingsSet.Default("Plinth").RoomBounding,"plinth defaults");
        Check(FinishSettingsSet.Default("Floor").GroupParameterName=="Отделка пола"&&FinishSettingsSet.Default("Floor").Placement=="Slab","floor defaults");
        Check(FinishSettingsSet.Default("Ceiling").GroupParameterName=="Отделка потолка"&&FinishSettingsSet.Default("Ceiling").OffsetMm==2700,"ceiling defaults");
        var set=new FinishSettingsSet();set.Get("Wall.Clean","Wall").HeightMm=2000;set.Get("Wall.Rough","Wall").HeightMm=3100;set.Get("Floor","Floor").OffsetMm=75;
        var restored=FinishSettingsSet.Deserialize(FinishSettingsSet.Serialize(set));
        Check(restored.Get("Wall.Clean","Wall").HeightMm==2000&&restored.Get("Wall.Rough","Wall").HeightMm==3100,"independent wall variants survive serialization");
        Check(restored.Get("Floor","Floor").OffsetMm==75,"other command settings preserved");
        Check(restored.Get("Ceiling","Ceiling").GroupParameterName=="Отделка потолка","new command defaults alongside saved settings");
        Check(FinishSettingsSet.Default("Floor").RoomParameterName=="Номер"&&FinishSettingsSet.Default("Ceiling").RoomParameterName=="Номер","new binding defaults");
        Check(!FinishSettingsSet.Default("Plinth").Join,"plinth join disabled");
        Check(FinishPlacement.Elevation("Floor","Slab",0,0,3000,150,80,100)==230,"floor thickness places bottom on slab, offset ignored");
        Check(FinishPlacement.Elevation("Floor","Room",0,50,3000,0,80,100)==150,"floor lower room boundary unchanged");
        Check(FinishPlacement.Elevation("Floor","Level",50,80,3000,0,80,100)==150,"floor level offset");
        Check(FinishPlacement.Elevation("Ceiling","Room",0,50,3100,3000,80,2700)==3100,"ceiling room height without saved offset");
        Check(FinishPlacement.Elevation("Ceiling","Slab",0,0,3100,3000,80,2700)==3000,"ceiling slab without saved offset");
        Check(FinishPlacement.Elevation("Ceiling","Level",50,0,3100,3000,80,2700)==2750,"ceiling level offset");
        var full=new[]{new[]{0d,1d}};
        var pieces=FinishPlacement.IntersectIntervals(full,new[]{new[]{-.1,.2},new[]{.4,.7},new[]{.9,1.2}},.0001);
        Check(pieces.Count==3&&pieces[0][0]==0&&pieces[2][1]==1,"two doorway gaps clipped to wall bounds");
        pieces=FinishPlacement.IntersectIntervals(pieces,new[]{new[]{0d,.15},new[]{.45,1d}},.0001);
        Check(pieces.Count==3&&pieces[0][1]==.15&&pieces[1][0]==.45,"material retained across all plinth sample heights");
        Check(!FinishPlacement.IntersectIntervals(full,new double[0][],.001).Any(),"entire wall interval in opening");
        pieces=FinishPlacement.IntersectIntervals(full,new[]{new[]{0d,.6},new[]{.4,1d}},.0001);
        Check(pieces.Count==1&&pieces[0][0]==0&&pieces[0][1]==1,"overlapping solids do not duplicate plinths");
        Check(!FinishPlacement.IntersectIntervals(full,new[]{new[]{.5,.500001}},.001).Any(),"short intervals below creation tolerance ignored");
        Check(RoomParameterPolicy.IsArchitectural("autodesk.parameter.group:data-1.0.0","autodesk.spec.aec:string.text-2.0.0","Отделка стен"),"custom architectural instance parameter allowed");
        Check(RoomParameterPolicy.IsArchitectural("autodesk.parameter.group:identityData-1.0.0","autodesk.spec.aec:string.text-2.0.0","Номер"),"room identity allowed");
        Check(!RoomParameterPolicy.IsArchitectural("autodesk.parameter.group:mechanicalLoads-1.0.0","number","Расчётная нагрузка"),"mechanical loads excluded");
        Check(!RoomParameterPolicy.IsArchitectural("autodesk.parameter.group:energyAnalysisRoomSpaceData-1.0.0","number","Коэффициент"),"energy analysis excluded");
        Check(!RoomParameterPolicy.IsArchitectural("data","autodesk.spec.aec.electrical:power-1.0.0","Мощность"),"electrical data type excluded");
        Check(!RoomParameterPolicy.IsArchitectural("data","number","Нагрузка на отопление"),"engineering load in generic group excluded");
        foreach(string excluded in new[]{"Категория","Уровень","IfcExportAs","Редактирует","Код стадии","Имя семейства","Имя типа","Изображение","Вариант конструкции","ВО_Площадь","во_Другая"})Check(!RoomParameterPolicy.IsArchitectural("data","string",excluded),"excluded room parameter "+excluded);
        Check(FinishSettingsSet.Default("Floor").TypeValueKey=="S:Пол"&&FinishSettingsSet.Default("Plinth").TypeValueKey=="S:Отделка плинтус","finish model group defaults");
        var floorRows=new[]{new FloorNumberItem{Id="f1",Type="A",Number="107"},new FloorNumberItem{Id="f2",Type="A",Number="101"},new FloorNumberItem{Id="f3",Type="A",Number="101"},new FloorNumberItem{Id="f4",Type="B",Number="104, 102;110\n111"}};
        var lists=FloorNumberLists.Build(floorRows);Check(lists["f1"]=="101, 107"&&lists["f2"]==lists["f1"],"same floor type gets sorted distinct numbers");Check(lists["f4"]=="102, 104, 110, 111","other floor type and existing list tokens");
        Check(FloorNumberLists.Build(floorRows.Take(1))["f1"]=="107","only active scope contributes numbers");Check(!FloorNumberLists.Build(new[]{new FloorNumberItem{Id="empty",Type="A",Number=" "}}).Any(),"empty floor group has no fabricated values");
        Check(FloorNumberLists.Build(new[]{new FloorNumberItem{Id="n",Type="A",Number="10, 2, 1"}})["n"]=="1, 2, 10","floor numbers sorted numerically");
        var partialFloors=FloorNumberLists.Build(new[]{new FloorNumberItem{Id="filled",Type="A",Number="101"},new FloorNumberItem{Id="blank",Type="A",Number=" "},new FloorNumberItem{Id="none",Type="B",Number=null},new FloorNumberItem{Id="tokens",Type="A",Number=",;\n"}});
        Check(partialFloors.Count==1&&partialFloors["filled"]=="101","empty source floor not processed even when same type has filled sources");
        Console.WriteLine("PASS: "+count+" wall finish settings, scope, filter and mapping checks. No Revit execution.");
    }
}
