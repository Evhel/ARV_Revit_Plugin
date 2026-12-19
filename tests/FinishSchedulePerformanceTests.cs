using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using FinishingSchedulePlugin;
internal static class FinishSchedulePerformanceTests
{
    static int checks;
    static readonly string[] Outputs={"ВО_Стены_Финишная_Материал","ВО_Стены_Финишная_Площадь","ВО_Потолки_Материал","ВО_Потолки_Площадь","ВО_СписокНомеровСтены","Тип плинтуса"};
    static void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
    static string Run(object command,Document doc,string wall="Wall",string ceiling="Ceiling",string plinth="Plinth",double factor=10)
    {
        try{return (string)command.GetType().GetMethod("ProcessRooms",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(command,new object[]{doc,wall,ceiling,plinth,factor});}
        catch(TargetInvocationException e){return "ERROR:"+e.InnerException.Message;}
    }
    static Document Demo(int rooms=12,int perRoom=10)
    {
        var doc=new Document();
        AddType(doc,1,BuiltInCategory.OST_Walls,"Wall","Краска");AddType(doc,2,BuiltInCategory.OST_Walls,"Wall","Плитка");
        AddType(doc,3,BuiltInCategory.OST_Ceilings,"Ceiling","Потолок");AddType(doc,4,BuiltInCategory.OST_Walls,"Plinth","Плинтус А");
        AddType(doc,5,BuiltInCategory.OST_Walls,"Plinth","Плинтус Б");AddType(doc,6,BuiltInCategory.OST_Walls,"Wall","");
        AddType(doc,7,BuiltInCategory.OST_Walls,"Other","Не участвует");AddType(doc,8,BuiltInCategory.OST_Walls,"Plinth","");
        int next=1000;
        for(int i=0;i<rooms;i++)
        {
            string number=(i+1).ToString(CultureInfo.InvariantCulture);
            var room=doc.Add(new Room{Id=new ElementId(100+i),Name="Помещение "+number,Category=BuiltInCategory.OST_Rooms,Number=number});
            room.Add("Номер",number);foreach(string name in Outputs)room.Add(name,"Прежнее значение");room.Add("ADSK_Длина плинтуса",99d,StorageType.Double);
            for(int j=0;j<perRoom;j++)AddElement(doc,next++,j%2+1,number,.1+(j+1)*2.719,0);
            AddElement(doc,next++,3,number,12.125,0);AddElement(doc,next++,4,number,0,2.5);AddElement(doc,next++,5,number,0,1.25);
            AddElement(doc,next++,6,number,9.3,0);AddElement(doc,next++,7,number,5,0);
        }
        // Unmatched invalid data must not start throwing because of eager indexing.
        var orphan=AddElement(doc,next++,8,"NO ROOM",0,1);orphan.Parameters.Remove("Length");
        var invalid=AddElement(doc,next++,9999,"NO ROOM",1,1);invalid.TypeId=ElementId.InvalidElementId;
        return doc;
    }
    static void AddType(Document doc,int id,BuiltInCategory cat,string group,string description)
    {
        var type=doc.Add(new ElementType{Id=new ElementId(id),Name="Тип "+id,Category=cat});type.Add("Группа модели",group);type.Add("ВО_Описание",description);
    }
    static Element AddElement(Document doc,int id,int type,string room,double area,double length)
    {
        var element=doc.Add(new Element{Id=new ElementId(id),Name="Отделка",Category=type==3?BuiltInCategory.OST_Ceilings:BuiltInCategory.OST_Walls,TypeId=new ElementId(type)});
        element.Add("ADSK_Группирование",room);element.Add("Площадь",area,StorageType.Double);element.Add("Length",length,StorageType.Double);return element;
    }
    static Room RoomAt(Document doc,int n=0){return doc.Elements.OfType<Room>().ElementAt(n);}
    static ElementType Type(Document doc,int id){return doc.Elements.OfType<ElementType>().Single(t=>t.Id.IntegerValue==id);}
    static string Snapshot(Document doc)
    {
        return string.Join("\n",doc.Elements.OfType<Room>().SelectMany(room=>Outputs.Concat(new[]{"ADSK_Длина плинтуса"}).Select(name=>{
            Parameter p;object value=room.Parameters.TryGetValue(name,out p)?p.Value:null;
            string text=value is double?((double)value).ToString("R",CultureInfo.InvariantCulture):value as string;
            return room.Id+"|"+name+"|"+text;
        })));
    }
    static void Compare(string label,Action<Document> change=null,string wall="Wall",string ceiling="Ceiling",string plinth="Plinth",double factor=10)
    {
        var before=Demo();var after=Demo();if(change!=null){change(before);change(after);}
        string expected=Run(new LegacyCommand(),before,wall,ceiling,plinth,factor);
        string actual=Run(new OptimizedCommand(),after,wall,ceiling,plinth,factor);
        Check(expected==actual,label+" summary/error");
        if(!expected.StartsWith("ERROR:"))Check(Snapshot(before)==Snapshot(after),label+" all room outputs unchanged");
    }
    static void Main()
    {
        var flagDoc=Demo();var flagCommand=new OptimizedCommand();
        Check(!Run(flagCommand,flagDoc).StartsWith("ERROR:"),"finish flagDoc run");
        Check(RoomAt(flagDoc).Parameters["ВО_Чистовая"].AsInteger()==1,"finish flag yes");
        foreach(var element in flagDoc.Elements.Where(e=>!(e is Room)&&!(e is ElementType)))element.Parameters["ADSK_Группирование"].Value="orphan";
        Check(!Run(flagCommand,flagDoc).StartsWith("ERROR:"),"finish rerun after removing all matches");
        Check(flagDoc.Elements.OfType<Room>().All(r=>r.Parameters["ВО_Чистовая"].AsInteger()==0),"finish flagDoc reset to no");
        foreach(var filters in new[]{new[]{"Wall","Нет","Нет"},new[]{"Нет","Ceiling","Нет"},new[]{"Нет","Нет","Plinth"}}){var only=Demo();Check(!Run(new OptimizedCommand(),only,filters[0],filters[1],filters[2]).StartsWith("ERROR:")&&RoomAt(only).Parameters["ВО_Чистовая"].AsInteger()==1,"finish wall/ceiling/plinth independently");}
        foreach(string culture in new[]{"ru-RU","en-US"})
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(culture);
            Compare("all branches "+culture);Compare("zero reserve",factor:0);Compare("100 percent reserve",factor:100);
            Compare("disabled plinth",plinth:"Нет");Compare("all disabled",wall:"Нет",ceiling:"Нет",plinth:"Нет");
            Compare("same walls and plinth group",plinth:"Wall");Compare("missing filter group",wall:"Not found",ceiling:"Not found",plinth:"Not found");
            Compare("duplicate room numbers",d=>{RoomAt(d,1).Number="1";RoomAt(d,1).Parameters["Номер"].Value="1";});
            Compare("custom Number different from built-in",d=>RoomAt(d).Parameters["Номер"].Value="2");
            Compare("null built-in Number",d=>RoomAt(d).Number=null);
            Compare("number fallback",d=>{RoomAt(d).Parameters.Remove("Номер");RoomAt(d).Add("Number","1");});
            Compare("empty and absent room numbers",d=>{RoomAt(d).Parameters["Номер"].Value="";RoomAt(d,1).Parameters.Remove("Номер");});
            Compare("case and whitespace exact match",d=>{RoomAt(d).Parameters["Номер"].Value=" 1 ";RoomAt(d,1).Number="a";RoomAt(d,1).Parameters["Номер"].Value="A";});
            Compare("group aliases",d=>{var t=Type(d,1);t.Parameters.Remove("Группа модели");t.Add("Model Group","Wall");});
            Compare("same description multiple types",d=>Type(d,2).Parameters["ВО_Описание"].Value="Краска");
            Compare("missing area becomes zero",d=>{foreach(var e in d.Elements.Where(e=>!(e is ElementType)&&e.Category==BuiltInCategory.OST_Walls))e.Parameters.Remove("Площадь");});
            Compare("Area alias",d=>{foreach(var e in d.Elements.Where(e=>!(e is ElementType)&&e.Category==BuiltInCategory.OST_Walls)){e.Parameters.Remove("Площадь");e.Add("Area",7.5,StorageType.Double);}});
            Compare("missing group not empty group",d=>Type(d,1).Parameters.Remove("Группа модели"),wall:"",plinth:"Нет");
            Compare("missing plinth parameter remains an error",d=>RoomAt(d).Parameters.Remove("ADSK_Длина плинтуса"));
            Compare("readonly output remains an error",d=>RoomAt(d).Parameters["ВО_Стены_Финишная_Материал"].IsReadOnly=true);
            Compare("wrong numeric type remains an error",d=>RoomAt(d).Parameters["ADSK_Длина плинтуса"].StorageType=StorageType.String);
            Compare("missing plinth description remains an error",d=>Type(d,4).Parameters["ВО_Описание"].Value=" ");
            Compare("missing plinth length remains an error",d=>d.Elements.First(e=>!(e is ElementType)&&e.TypeId.IntegerValue==4).Parameters.Remove("Length"));
            Compare("empty rooms",d=>d.Elements.RemoveAll(e=>e is Room));
        }
        var oldDoc=Demo();var newDoc=Demo();var oldCommand=new LegacyCommand();var newCommand=new OptimizedCommand();
        Run(oldCommand,oldDoc);Run(newCommand,newDoc);
        Type(oldDoc,1).Parameters["ВО_Описание"].Value="После изменения";Type(newDoc,1).Parameters["ВО_Описание"].Value="После изменения";
        Check(Run(oldCommand,oldDoc,factor:5)==Run(newCommand,newDoc,factor:5)&&Snapshot(oldDoc)==Snapshot(newDoc),"no stale type/quantity cache across repeated runs");
        Check(!Run(new OptimizedCommand(),Demo()).StartsWith("ERROR:"),"ordinary run succeeds");
        var largeOld=Demo(300,60);var largeNew=Demo(300,60);largeOld.Reset();largeNew.Reset();var watch=Stopwatch.StartNew();
        var oldResult=Run(new LegacyCommand(),largeOld);long oldMs=watch.ElapsedMilliseconds;watch.Restart();var newResult=Run(new OptimizedCommand(),largeNew);long newMs=watch.ElapsedMilliseconds;
        Check(oldResult==newResult&&Snapshot(largeOld)==Snapshot(largeNew),"large model quantities/grouping/text identical");
        Check(largeNew.GroupingReads<largeOld.GroupingReads/100,"grouping reads scale with elements instead of rooms times elements");
        Check(largeNew.TypeReads<=8&&largeNew.DescriptionReads<=7,"type and description each read once per run");
        Check(largeNew.Writes<largeOld.Writes,"intermediate area writes removed");
        // The window uses the actual method before and after the change on the same fake model.
        var oldWindow=new LegacyWindow();var newWindow=new OptimizedWindow();var uiOld=Demo(100,30);var uiNew=Demo(100,30);uiOld.Reset();uiNew.Reset();
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var oldValues=(List<string>)typeof(LegacyWindow).GetMethod("GetTypeParameterValues",flags).Invoke(oldWindow,new object[]{uiOld,BuiltInCategory.OST_Walls});
        var newValues=(List<string>)typeof(OptimizedWindow).GetMethod("GetTypeParameterValues",flags).Invoke(newWindow,new object[]{uiNew,BuiltInCategory.OST_Walls});
        Check(oldValues.SequenceEqual(newValues),"window filter lists identical");Check(uiNew.TypeReads<=7&&uiNew.GroupReads<=7,"window reads each used type once");
        Console.WriteLine("PASS: "+checks+" before/after output, error, cache freshness and operation-count checks using actual methods and API doubles.");
        Console.WriteLine("BENCHMARK (API doubles, not Revit): 300 rooms, "+largeOld.Elements.Count(e=>!(e is ElementType)&&!(e is Room))+" finish elements; grouping reads "+largeOld.GroupingReads+" -> "+largeNew.GroupingReads+"; type reads "+largeOld.TypeReads+" -> "+largeNew.TypeReads+"; writes "+largeOld.Writes+" -> "+largeNew.Writes+"; elapsed "+oldMs+" -> "+newMs+" ms.");
    }
}
