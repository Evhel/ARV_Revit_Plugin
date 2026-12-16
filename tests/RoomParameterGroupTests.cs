using System;
using System.Collections.Generic;
// API doubles exercise actual catalog methods. They do not emulate a Revit session.
public enum BuiltInParameterGroup { INVALID=-1, PG_DATA=1, PG_MECHANICAL_LOADS=2, PG_ENERGY_ANALYSIS=3 }
public enum StorageType { None, String }
public class Element { public List<Parameter> Parameters=new List<Parameter>(); }
public class Room:Element { }
public class ForgeTypeId { public string TypeIdValue; public string TypeId=>TypeIdValue; }
public class Definition
{
    public string Name; public BuiltInParameterGroup ParameterGroup; public string DataType="string";
    public static int Conversions;
    public ForgeTypeId GetGroupTypeId(){Conversions++;throw new ArgumentOutOfRangeException("builtInParamGroup");}
    public ForgeTypeId GetDataType(){return new ForgeTypeId{TypeIdValue=DataType};}
}
public class Parameter { public Definition Definition; public Element Element; public StorageType StorageType=StorageType.String; public bool IsReadOnly; }
public class WFParameter { public string Key,Name; }
public class WFValue { }
public static class WallFinishParameters
{
    public static string Key(Parameter p)=>p.Definition.Name;
    public static WFValue Read(Parameter p)=>new WFValue();
}
public static class Tests
{
    static int checks;
    static void Check(bool value,string name){checks++;if(!value)throw new Exception(name);}
    static void Add(Element room,string name,BuiltInParameterGroup group,string type="string")
    {room.Parameters.Add(new Parameter{Element=room,Definition=new Definition{Name=name,ParameterGroup=group,DataType=type}});}
    public static void Main()
    {
        var room=new Room();
        Add(room,"Number",BuiltInParameterGroup.PG_DATA);
        Add(room,"Unknown",(BuiltInParameterGroup)12345);
        Add(room,"Custom finish",BuiltInParameterGroup.INVALID);
        Add(room,"Load",BuiltInParameterGroup.PG_MECHANICAL_LOADS);
        Add(room,"Energy",BuiltInParameterGroup.PG_ENERGY_ANALYSIS);
        Add(room,"Electrical",BuiltInParameterGroup.PG_DATA,"spec.electrical.current");
        Add(room,"ВО_Описание",BuiltInParameterGroup.PG_DATA);
        Add(room,"Отделка стен",BuiltInParameterGroup.PG_DATA);
        room.Parameters.Add(new Parameter{Element=room});
        var found=CatalogProbe.Read(room);
        Check(found.Count==3,"Only architectural room parameters survive");
        Check(found.ContainsKey("Number"),"Valid parameter before unknown group survives");
        Check(found.ContainsKey("Отделка стен"),"Valid parameter after unknown group survives");
        Check(found.ContainsKey("Custom finish"),"Known ungrouped custom parameter survives");
        Check(!found.ContainsKey("Unknown"),"Unknown enum is ignored");
        Check(!found.ContainsKey("Load")&&!found.ContainsKey("Energy")&&!found.ContainsKey("Electrical"),"Engineering parameters remain excluded");
        Check(!found.ContainsKey("ВО_Описание"),"Service name remains excluded");
        Check(Definition.Conversions==0,"Throwing group conversion is never called");
        var other=new Element();Add(other,"Number",BuiltInParameterGroup.PG_DATA);
        Check(CatalogProbe.Read(other).Count==0,"Only room instance parameters accepted");
        Console.WriteLine("Room parameter groups: "+checks+" checks passed (API doubles).");
    }
}
