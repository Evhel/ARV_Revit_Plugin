using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using WallStartSchedule;
using ARV.Productivity;
internal static class QuantitySchedulePerformanceTests
{
    static int checks;
    static void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
    static Document Rough(int count=12,int perRoom=20)
    {
        var doc=new Document();for(int t=1;t<=5;t++){var type=doc.Add(new ElementType{Id=new ElementId(t),Name="Тип "+t,Category=BuiltInCategory.OST_Walls});type.Add("ВО_Описание","Отделка "+t);}
        int next=10000;
        for(int i=0;i<count;i++)
        {
            string number=(i+1).ToString(CultureInfo.InvariantCulture);var room=doc.Add(new Room{Id=new ElementId(100+i),Name="Комната",Number=number,Area=10,Category=BuiltInCategory.OST_Rooms});
            room.Add("ВО_СписокНомеровСтены_Черновая","прежнее");
            for(int c=1;c<=5;c++){room.Add("ВО_Стены_Черновая_"+c+"_Материал","прежнее");room.Add("ВО_Стены_Черновая_"+c+"_Площадь",99d,StorageType.Double);}
            for(int j=0;j<perRoom;j++){var wall=doc.Add(new Wall{Id=new ElementId(next++),Name="Стена",TypeId=new ElementId(j%5+1),Category=BuiltInCategory.OST_Walls});wall.Add("ADSK_Группирование",number);wall.Add("Area",.37+j*2.719,StorageType.Double);}
        }
        return doc;
    }
    static Dictionary<int,ElementId> Types(params int[] columns){return columns.ToDictionary(c=>c,c=>new ElementId(c));}
    static string State(Document doc){return string.Join("\n",doc.Elements.Where(e=>e is Room||e is Floor).SelectMany(e=>e.Parameters.Where(p=>p.Key!="ВО_Черновая").OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>e.Id+"|"+p.Key+"|"+(p.Value.Value is double?((double)p.Value.Value).ToString("R",CultureInfo.InvariantCulture):Convert.ToString(p.Value.Value,CultureInfo.InvariantCulture)))));}
    static string Result(CalculateResult r){return r.Success+"|"+r.ErrorMessage+"|"+r.RoomsCount+"|"+r.TotalWallsCount+"|"+r.FilteredWallsCount;}
    static void RoughCompare(string label,Action<Document> change=null,double reserve=10,Dictionary<int,ElementId> types=null)
    {
        var old=Rough();var current=Rough();if(change!=null){change(old);change(current);}var selected=types??Types(1,3,5);
        var a=new LegacyWallStartCalculator(old).CalculateAndWrite(selected,reserve);var b=new OptimizedWallStartCalculator(current).CalculateAndWrite(selected,reserve);
        Check(Result(a)==Result(b),"rough "+label+" result/error");Check(State(old)==State(current),"rough "+label+" parameters/rollback");
    }
    static Document Floors(int count=15,int extras=12)
    {
        var doc=new Document();doc.Add(new Level{Id=new ElementId(1),Name="01 этаж",UniqueId="L1",Elevation=0});doc.Add(new Level{Id=new ElementId(2),Name="02 этаж",UniqueId="L2",Elevation=10});
        for(int i=0;i<count;i++)
        {
            var floor=doc.Add(new Floor{Id=new ElementId(100+i),Name="Пол",TypeId=new ElementId(20+i%3),LevelId=new ElementId(1+i%2),Category=BuiltInCategory.OST_Floors});
            floor.Add("ADSK_Группирование",i%7==0?" ;,\n":(count-i).ToString()+", "+(i+1));floor.Add("ВО_Элемент_СписокНомеров","прежнее");
            for(int j=0;j<extras;j++)floor.Add("Параметр "+j,"x");
            foreach(var parameter in floor.Parameters.Values){parameter.Shared=true;parameter.GuidValue=new Guid(parameter.Id.IntegerValue,0,0,new byte[8]);}
        }
        return doc;
    }
    static Floor FloorAt(Document doc,int i=0){return doc.Elements.OfType<Floor>().ElementAt(i);}
    static void Options(Document doc,int scope,string level)
    {
        var floor=FloorAt(doc);FloorScheduleWindow.NextOptions=new FloorScheduleOptions{Scope=scope,LevelUid=level,Source=new WFParameter{Key=WallFinishParameters.Key(floor.Parameters["ADSK_Группирование"]),Name="ADSK_Группирование"},Target=new WFParameter{Key=WallFinishParameters.Key(floor.Parameters["ВО_Элемент_СписокНомеров"]),Name="ВО_Элемент_СписокНомеров"}};
    }
    static string Catalog(){var c=FloorScheduleWindow.LastCatalog;return string.Join("|",c.Sources.Select(p=>p.Key+" "+p.Name))+"#"+string.Join("|",c.Targets.Select(p=>p.Key+" "+p.Name))+"#"+string.Join("|",c.Levels.Select(p=>p.Uid));}
    static string FloorRun(QuantityProbe command,Document doc,int scope=0,string level="L1")
    {
        Options(doc,scope,level);command.Document=doc;
        try{return command.Invoke()+"|"+command.ReportText;}catch(Exception e){return "ERROR:"+e.GetType().Name+"|"+e.Message;}
    }
    static void FloorCompare(string label,Action<Document> change=null,int scope=0,string level="L1")
    {
        var old=Floors();var current=Floors();if(change!=null){change(old);change(current);}
        string a=FloorRun(new LegacyFloorCommand(),old,scope,level);string ca=Catalog();string b=FloorRun(new OptimizedFloorCommand(),current,scope,level);string cb=Catalog();
        Check(a==b,"floor "+label+" result/report");Check(State(old)==State(current),"floor "+label+" outputs/rollback");Check(ca==cb,"floor "+label+" source/target/level choices");
    }
    static void Main()
    {
        var flags=Rough();var flagCalculator=new OptimizedWallStartCalculator(flags);
        Check(flagCalculator.CalculateAndWrite(Types(1),0).Success,"rough flags run");
        Check(flags.Elements.OfType<Room>().All(r=>r.Parameters["ВО_Черновая"].AsInteger()==1),"rough flags yes");
        foreach(var wall in flags.Elements.OfType<Wall>())wall.Parameters["ADSK_Группирование"].Value="orphan";
        Check(flagCalculator.CalculateAndWrite(Types(1),0).Success,"rough flags rerun");
        Check(flags.Elements.OfType<Room>().All(r=>r.Parameters["ВО_Черновая"].AsInteger()==0),"rough flags reset no");
        var nonSelected=Rough();foreach(var wall in nonSelected.Elements.OfType<Wall>())wall.TypeId=new ElementId(2);
        Check(new OptimizedWallStartCalculator(nonSelected).CalculateAndWrite(Types(1),0).Success&&nonSelected.Elements.OfType<Room>().All(r=>r.Parameters["ВО_Черновая"].AsInteger()==0),"rough only selected types count");
        foreach(var culture in new[]{"ru-RU","en-US"})
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(culture);
            RoughCompare("normal "+culture);RoughCompare("all columns",types:Types(1,2,3,4,5));RoughCompare("sparse columns",types:Types(5));RoughCompare("zero reserve",reserve:0);RoughCompare("100 percent reserve",reserve:100);
            RoughCompare("negative reserve",reserve:-1);RoughCompare("nonfinite reserve",reserve:double.NaN);RoughCompare("empty selection",types:Types());
            RoughCompare("duplicate type",types:new Dictionary<int,ElementId>{{1,new ElementId(1)},{3,new ElementId(1)}});RoughCompare("invalid column",types:Types(6));
            RoughCompare("no rooms",d=>d.Elements.RemoveAll(e=>e is Room));RoughCompare("unplaced rooms",d=>{foreach(var room in d.Elements.OfType<Room>())room.Area=0;});
            RoughCompare("duplicate room numbers",d=>d.Elements.OfType<Room>().ElementAt(1).Number="1");RoughCompare("empty number",d=>d.Elements.OfType<Room>().First().Number=" ");
            RoughCompare("exact whitespace match",d=>d.Elements.OfType<Room>().First().Number=" 1");RoughCompare("no matching walls",d=>{foreach(var wall in d.Elements.OfType<Wall>())wall.Parameters["ADSK_Группирование"].Value="orphan";});
            RoughCompare("missing output",d=>d.Elements.OfType<Room>().First().Parameters.Remove("ВО_Стены_Черновая_5_Материал"));
            RoughCompare("readonly unused column",d=>d.Elements.OfType<Room>().First().Parameters["ВО_Стены_Черновая_2_Материал"].IsReadOnly=true);
            RoughCompare("wrong area type",d=>d.Elements.OfType<Room>().First().Parameters["ВО_Стены_Черновая_1_Площадь"].StorageType=StorageType.String);
            RoughCompare("missing description",d=>d.Elements.OfType<ElementType>().First().Parameters["ВО_Описание"].Value=" ");
            RoughCompare("missing wall area",d=>d.Elements.OfType<Wall>().First().Parameters.Remove("Area"));
            RoughCompare("write refusal",d=>d.Elements.OfType<Room>().First().Parameters["ВО_Стены_Черновая_1_Материал"].Reject=true);
            RoughCompare("commit failure",d=>d.FailCommit=true);
            FloorCompare("normal "+culture);FloorCompare("level scope",scope:2);FloorCompare("missing level",scope:2,level:"missing");
            FloorCompare("preselected scope",d=>d.Selected=d.Elements.OfType<Floor>().Take(5).Cast<Element>().ToList(),scope:1);
            FloorCompare("picked scope",d=>d.Picked=d.Elements.OfType<Floor>().Skip(3).Take(5).Cast<Element>().ToList(),scope:1);
            FloorCompare("empty sources",d=>{foreach(var f in d.Elements.OfType<Floor>())f.Parameters["ADSK_Группирование"].Value=" ;,\n";});
            FloorCompare("case insensitive tokens",d=>FloorAt(d,1).Parameters["ADSK_Группирование"].Value="a;A;10\r\n2");
            FloorCompare("readonly target",d=>FloorAt(d,1).Parameters["ВО_Элемент_СписокНомеров"].IsReadOnly=true);
            FloorCompare("missing target",d=>FloorAt(d,1).Parameters.Remove("ВО_Элемент_СписокНомеров"));
            FloorCompare("wrong target storage",d=>FloorAt(d,1).Parameters["ВО_Элемент_СписокНомеров"].StorageType=StorageType.Double);
            FloorCompare("write refusal",d=>FloorAt(d,1).Parameters["ВО_Элемент_СписокНомеров"].Reject=true);
            FloorCompare("subtransaction rejection",d=>d.FailSubAt=2);FloorCompare("commit rejection",d=>d.FailCommit=true);
            FloorCompare("regeneration failure",d=>d.FailRegeneration=true);
            FloorScheduleWindow.Accepted=false;FloorCompare("window cancel");FloorScheduleWindow.Accepted=true;
        }
        var oldRough=Rough(300,50);var newRough=Rough(300,50);var selected=Types(1,2,3,4,5);
        var oldCalc=new LegacyWallStartCalculator(oldRough);var newCalc=new OptimizedWallStartCalculator(newRough);oldRough.Reset();newRough.Reset();
        var ra=oldCalc.CalculateAndWrite(selected,10);var rb=newCalc.CalculateAndWrite(selected,10);
        Check(Result(ra)==Result(rb)&&State(oldRough)==State(newRough),"rough large results identical");
        Check(newRough.DescriptionReads==5&&oldRough.DescriptionReads==1500,"rough descriptions read once per used type");
        Check(newRough.TypeIdReads<oldRough.TypeIdReads/4,"rough type-id reads reduced");Check(newRough.Writes<oldRough.Writes,"rough temporary resets removed");
        Console.WriteLine("ROUGH workload: 300 rooms / 15000 walls; description reads "+oldRough.DescriptionReads+" -> "+newRough.DescriptionReads+"; type-id reads "+oldRough.TypeIdReads+" -> "+newRough.TypeIdReads+"; writes "+oldRough.Writes+" -> "+newRough.Writes+".");
        oldRough.Reset();newRough.Reset();oldCalc.CalculateAndWrite(selected,10);newCalc.CalculateAndWrite(selected,10);Check(newRough.Writes==0&&oldRough.Writes>0&&State(oldRough)==State(newRough),"rough repeat writes nothing if unchanged");
        oldRough.Elements.OfType<ElementType>().First().Parameters["ВО_Описание"].Value="Новый материал";newRough.Elements.OfType<ElementType>().First().Parameters["ВО_Описание"].Value="Новый материал";
        Check(Result(oldCalc.CalculateAndWrite(selected,5))==Result(newCalc.CalculateAndWrite(selected,5))&&State(oldRough)==State(newRough),"rough cache fresh on next run");
        var oldFloors=Floors(2000,50);var newFloors=Floors(2000,50);oldFloors.Reset();newFloors.Reset();
        Check(FloorRun(new LegacyFloorCommand(),oldFloors,2)==FloorRun(new OptimizedFloorCommand(),newFloors,2)&&State(oldFloors)==State(newFloors),"large floor outputs/reports identical");
        Check(newFloors.KeyReads<oldFloors.KeyReads/100,"floor parameter descriptors cached without sampling instances");
        Check(newFloors.ExplicitRegenerations==0&&oldFloors.ExplicitRegenerations>800&&newFloors.AutomaticRegenerations==1,"floor regenerates at outer commit rather than each item");
        Check(newFloors.TypeReads==0&&oldFloors.TypeReads==2000,"floor level lookup uses selected level id once");
        Console.WriteLine("FLOOR workload: 2000 floors / level scope; parameter-key reads "+oldFloors.KeyReads+" -> "+newFloors.KeyReads+"; level lookups "+oldFloors.TypeReads+" -> "+newFloors.TypeReads+"; explicit regenerations "+oldFloors.ExplicitRegenerations+" -> "+newFloors.ExplicitRegenerations+" (+1 automatic commit).");
        var probeDoc=Floors();var probe=new DefaultBatchProbe{Document=probeDoc};probe.Invoke();Check(probeDoc.ExplicitRegenerations==probeDoc.Elements.OfType<Floor>().Count(),"other tools retain per-item regeneration by default");
        var ignored=Floors();FloorAt(ignored,1).Parameters["ВО_Элемент_СписокНомеров"].IgnoreSet=true;var guarded=new OptimizedFloorCommand();string guardedReport=FloorRun(guarded,ignored);Check(guardedReport.Contains("Revit не сохранил список номеров")&&FloorAt(ignored,1).Parameters["ВО_Элемент_СписокНомеров"].AsString()=="прежнее","floor false success becomes an isolated reported failure");
        Console.WriteLine("PASS: "+checks+" rough/floor before-after, rollback, catalog and operation-count checks using actual methods on API doubles. Not native Revit timing.");
    }
}
