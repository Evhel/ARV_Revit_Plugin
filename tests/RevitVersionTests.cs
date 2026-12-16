#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using ARV.Common;
using ARV.ElementViews;
using ARV.AreaReinforcementHosts;
using ARV.Productivity;
using Autodesk.Revit.DB;

// API doubles exercise the actual compatibility helper without loading Revit.
namespace Autodesk.Revit.DB
{
    public enum BuiltInCategory { Example=-2000011 }
    public enum BuiltInParameter { Example=-1000000 }
    public sealed class ElementId
    {
        public long Value {get;}
        public int IntegerValue => checked((int)Value);
        public ElementId(long value){Value=value;}
        public ElementId(BuiltInCategory value){Value=(long)value;}
        public ElementId(BuiltInParameter value){Value=(long)value;}
    }
    public class FilterRule { }
    public class SlabShapeEditor { }
    public class Floor {public SlabShapeEditor SlabShapeEditor=>null;public SlabShapeEditor GetSlabShapeEditor()=>null;}
    public static class ParameterFilterRuleFactory
    {
        public static FilterRule CreateEqualsRule(ElementId id,string text,bool sensitive)=>new FilterRule();
        public static FilterRule CreateEqualsRule(ElementId id,string text)=>new FilterRule();
        public static FilterRule CreateBeginsWithRule(ElementId id,string text,bool sensitive)=>new FilterRule();
        public static FilterRule CreateBeginsWithRule(ElementId id,string text)=>new FilterRule();
    }
}
public static class RevitVersionTests
{
    private static int checks;
    private static void Check(bool value,string name){if(!value)throw new Exception(name);checks++;}
    public static void Main(string[] args)
    {
#if REVIT2024
        ArvId first=9007199254740993L;
        Check(ElementIds.Create(long.MaxValue).GetIdValue()==long.MaxValue,"Full Int64 ID");
#else
        ArvId first=123456;
        bool rejected=false;try{ElementIds.Create((long)int.MaxValue+1);}catch(OverflowException){rejected=true;}
        Check(rejected,"2022 rejects overflow instead of truncating");
#endif
        Check(ElementIds.Create(first).GetIdValue()==first,"Read/write ID");
        Check(ElementIds.Create(BuiltInCategory.Example).GetIdValue()==-2000011,"Built-in category");
        Check(ElementIds.Create(BuiltInParameter.Example).GetIdValue()==-1000000,"Built-in parameter");
#if REVIT2024
        Check(TemplateBatchSettings.SettingsPath.Contains("Revit2024"),"2024 settings folder" );
#else
        Check(TemplateBatchSettings.SettingsPath.Contains("Revit2022"),"2022 settings folder" );
#endif
        var chosen=new Choice{Id=first,Name="Template",Key="key"};
        var saved=SavedChoice.From(chosen);
        var serializer=new DataContractJsonSerializer(typeof(SavedChoice));
        using(var stream=new MemoryStream())
        {
            serializer.WriteObject(stream,saved);stream.Position=0;
            var restored=(SavedChoice)serializer.ReadObject(stream);
            Check(restored.Id==first,"Saved choice JSON roundtrip");
            Check(restored.Resolve(new[]{chosen},"template")==chosen,"Resolve saved choice");
        }
        using(var stream=new MemoryStream(Encoding.UTF8.GetBytes("{\"Id\":123,\"Name\":\"Legacy\",\"Key\":\"key\"}")))
            Check(((SavedChoice)serializer.ReadObject(stream)).Id==123,"Legacy Int32 JSON");
        var settings=new UserSettings{SectionType=saved,TitleBlock=saved,Rows=Enumerable.Range(1,7).Select(n=>new SavedRow{Label=n.ToString(),Template=saved,Viewport=saved}).ToList()};
        SettingsFile.Save(args[0],settings);
        var reopened=SettingsFile.Load(args[0]);
        Check(reopened.TitleBlock.Id==first&&reopened.Rows.All(r=>r.Template.Id==first&&r.Viewport.Id==first),"Settings file roundtrip");
        var selected=ElementViewMath.Select(new[]{new ElementCandidate{Id=first+1,Value="A",GroupKey="A"},new ElementCandidate{Id=first,Value="A",GroupKey="A"}},true);
        Check(selected.Count==1&&selected[0].Id==first,"Selection tie-break preserves ID");
        Check(ToolMath.DeleteCandidates(new[]{new[]{first+1,first}.AsEnumerable()}).SequenceEqual(new[]{first+1}),"Duplicate candidates preserve ID");
        Check(HostMatchingMath.UniqueHost(new[]{first,first})==first,"Unique reinforcement host");
        bool ambiguous=false;try{HostMatchingMath.UniqueHost(new[]{first,first+1});}catch(InvalidOperationException){ambiguous=true;}
        Check(ambiguous,"Ambiguous reinforcement hosts rejected");
        Check(HostMatchingMath.LowerPointIndices(new[]{0.0,2.0,0.0},0.01).SequenceEqual(new[]{0,2}),"Line indexes remain Int32");
        var request=new ScheduleRequest{SourceId=first,ViewParameterId=first+1};
        Check(request.SourceId==first&&request.ViewParameterId==first+1,"Schedule IDs");
        Check(new ViewRow{TemplateId=first,ViewportTypeId=first+1}.ViewportTypeId==first+1,"View IDs");
        Console.WriteLine("PASS: "+checks+" ID/selection/settings checks; ID type "+typeof(ArvId).Name);
    }
}
