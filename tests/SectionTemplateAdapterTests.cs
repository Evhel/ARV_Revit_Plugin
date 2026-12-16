using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ARV.ElementViews;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
internal static class SectionTemplateAdapterTests
{
    static int count;
    static void Check(bool value,string message){count++;if(!value)throw new Exception(message);}
    static void Main()
    {
        var doc=new Document();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var section=new ViewSection{Doc=doc,Id=new ElementId(1)};
        var source=new View{Doc=doc,Id=new ElementId(2),IsTemplate=true,ViewType=ViewType.FloorPlan,Name="План 1:50",Scale=50,UniqueId="source",VersionGuid=Guid.NewGuid()};
        source.ParameterIds.AddRange(new[]{new ElementId(1),new ElementId(2),new ElementId(999)});source.NonControlled.Add(new ElementId(2));doc.Views.Add(source);
        var adapted=SectionTemplateAdapter.Resolve(doc,section,source,names);
        Check(adapted.IsTemplate&&adapted.ViewType==ViewType.Section,"must remain a section template");
        Check(adapted.Id.IntegerValue!=source.Id.IntegerValue&&adapted.Scale==50,"plan template converted with its scale");
        Check(section.Applied==source&&doc.Creates==1,"actual one-time application precedes snapshot creation");
        Check(adapted.NonControlled.Any(id=>id.IntegerValue==2)&&!adapted.NonControlled.Any(id=>id.IntegerValue==1),"common source include flags retained");
        Check(!adapted.NonControlled.Any(id=>id.IntegerValue==(int)BuiltInParameter.VIEW_SCALE),"scale controlled by compatible template");
        Check(source.Name=="План 1:50"&&source.NonControlled.Count==1&&source.Applied==null,"original plan template unchanged");
        var second=new ViewSection{Doc=doc,Id=new ElementId(3)};
        Check(SectionTemplateAdapter.Resolve(doc,second,source,names)==adapted&&doc.Creates==1,"identical plan revision reuses snapshot");
        Check(second.Applied==null,"reusing template does not apply one-time settings again");
        source.VersionGuid=Guid.NewGuid();var next=SectionTemplateAdapter.Resolve(doc,second,source,names);
        Check(next!=adapted&&doc.Creates==2,"edited plan gets a new snapshot without modifying previous snapshot");
        Check(next.Name!=adapted.Name,"snapshot names unique");
        var differentType=new ViewSection{Doc=doc,Id=new ElementId(4),TypeId=9};
        Check(SectionTemplateAdapter.Resolve(doc,differentType,source,names)!=next,"section type participates in snapshot key");
        Check(SectionTemplateAdapter.Resolve(doc,section,adapted,names)==adapted,"direct compatible template assigned without adaptation");
        foreach(var type in new[]{ViewType.CeilingPlan,ViewType.EngineeringPlan})
        {
            source.ViewType=type;source.VersionGuid=Guid.NewGuid();
            Check(SectionTemplateAdapter.Resolve(doc,section,source,names).ViewType==ViewType.Section,"ceiling/structural plan remains section");
        }
        source.ViewType=ViewType.ThreeD;bool rejected=false;
        try{SectionTemplateAdapter.Resolve(doc,section,source,names);}catch(InvalidOperationException){rejected=true;}
        Check(rejected,"unsupported template type rejected");
        source.IsTemplate=false;rejected=false;
        try{SectionTemplateAdapter.Resolve(doc,section,source,names);}catch(InvalidOperationException){rejected=true;}
        Check(rejected,"ordinary view cannot masquerade as template");
        Console.WriteLine("PASS: "+count+" section-template adapter behavior checks on API doubles. No native Revit execution.");
    }
}
namespace Autodesk.Revit.DB
{
    public enum ViewType{Section,FloorPlan,CeilingPlan,EngineeringPlan,ThreeD}
    public enum BuiltInParameter{VIEW_SCALE=-1005150}
    public class ElementId
    {
        public int IntegerValue;public ElementId(int value){IntegerValue=value;}
        public static readonly ElementId InvalidElementId=new ElementId(-1);
    }
    public class View
    {
        public Document Doc;public ElementId Id;public bool IsTemplate,CropBoxActive,CropBoxVisible;public ViewType ViewType;public string Name,UniqueId;public Guid VersionGuid;public int Scale;public View Applied;
        public List<ElementId> ParameterIds=new List<ElementId>();public List<ElementId> NonControlled=new List<ElementId>();
        private Entity marker;
        public bool IsValidViewTemplate(ElementId id){return Doc.Views.Any(v=>v.Id.IntegerValue==id.IntegerValue&&v.IsTemplate&&v.ViewType==ViewType.Section);}
        public void ApplyViewTemplateParameters(View source){Applied=source;Scale=source.Scale;}
        public ElementId ViewTemplateId{get;set;}
        public ICollection<ElementId> GetTemplateParameterIds(){return ParameterIds;}
        public ICollection<ElementId> GetNonControlledTemplateParameterIds(){return NonControlled;}
        public void SetNonControlledTemplateParameterIds(ICollection<ElementId> ids){NonControlled=ids.ToList();}
        public Entity GetEntity(Schema s){return marker??new Entity(null);}
        public void SetEntity(Entity e){marker=e;}
    }
    public class ViewSection:View
    {
        public int TypeId=7;public ElementId GetTypeId(){return new ElementId(TypeId);}
        public View CreateViewTemplate()
        {
            Doc.Creates++;var view=new View{Doc=Doc,Id=new ElementId(100+Doc.Creates),IsTemplate=true,ViewType=ViewType.Section,Scale=Scale,Name="Разрез"};
            view.ParameterIds.AddRange(new[]{new ElementId(1),new ElementId(2),new ElementId(3),new ElementId((int)BuiltInParameter.VIEW_SCALE)});Doc.Views.Add(view);return view;
        }
    }
    public class Document{public int Creates;public List<View> Views=new List<View>();public void Regenerate(){}}
    public class FilteredElementCollector:IEnumerable<View>
    {
        readonly Document doc;public FilteredElementCollector(Document value){doc=value;}public FilteredElementCollector OfClass(Type type){return this;}
        public IEnumerator<View> GetEnumerator(){return doc.Views.GetEnumerator();}IEnumerator IEnumerable.GetEnumerator(){return GetEnumerator();}
    }
}
namespace Autodesk.Revit.DB.ExtensibleStorage
{
    public enum AccessLevel{Public}
    public class Schema
    {
        internal static Schema Instance;public static Schema Lookup(Guid id){return Instance;}public string GetField(string name){return name;}
    }
    public class SchemaBuilder
    {
        public SchemaBuilder(Guid id){}public void SetSchemaName(string name){}public void SetReadAccessLevel(AccessLevel l){}public void SetWriteAccessLevel(AccessLevel l){}public void AddSimpleField(string name,Type t){}
        public Schema Finish(){return Schema.Instance=new Schema();}
    }
    public class Entity
    {
        readonly Schema schema;string value;public Entity(Schema s){schema=s;}public bool IsValid(){return schema!=null;}
        public void Set(string field,string v){value=v;}public T Get<T>(string field){return (T)(object)value;}
    }
}
