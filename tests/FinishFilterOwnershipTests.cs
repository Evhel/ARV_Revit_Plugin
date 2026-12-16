using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using ARV.Productivity;
namespace Autodesk.Revit.DB
{
 public enum BuiltInCategory{OST_Walls=1,OST_Floors=2,OST_Ceilings=3,OST_StructuralFraming=4,OST_StructuralColumns=5,OST_StructuralFoundation=6,OST_AreaRein=7,OST_PathRein=8,OST_Rebar=9}
 public enum BuiltInParameter{ALL_MODEL_MARK=-10,REBAR_ELEM_HOST_MARK=-11}
 public class ElementId{public static readonly ElementId InvalidElementId=new ElementId(-1);public int IntegerValue;public ElementId(int value){IntegerValue=value;}public ElementId(BuiltInParameter value):this((int)value){}public override bool Equals(object o)=>(o as ElementId)?.IntegerValue==IntegerValue;public override int GetHashCode()=>IntegerValue;}
 public partial class Document{public Dictionary<int,Element> Elements=new Dictionary<int,Element>();public Element GetElement(ElementId id)=>Elements.ContainsKey(id.IntegerValue)?Elements[id.IntegerValue]:null;}
 public partial class Element
 {
  public string Name;public Document Document;private Dictionary<Guid,Entity> entities=new Dictionary<Guid,Entity>();
  public Entity GetEntity(Schema schema)=>entities.ContainsKey(schema.Id)?entities[schema.Id]:new Entity(null);
  public void SetEntity(Entity entity){entities[entity.Schema.Id]=entity;}
 }
 public class ParameterElement:Element{}
 public class ElementFilter{}
 public class FilterRule{private ElementId id;public FilterRule(int value){id=new ElementId(value);}public ElementId GetRuleParameter()=>id;}
 public class ElementParameterFilter:ElementFilter{public List<FilterRule> Rules=new List<FilterRule>();public IList<FilterRule> GetRules()=>Rules;}
 public class LogicalAndFilter:ElementFilter{public List<ElementFilter> Filters=new List<ElementFilter>();public IList<ElementFilter> GetFilters()=>Filters;}
 public class LogicalOrFilter:ElementFilter{public List<ElementFilter> Filters=new List<ElementFilter>();public IList<ElementFilter> GetFilters()=>Filters;}
 public class ParameterFilterElement:Element
 {
  public List<ElementId> Categories=new List<ElementId>();public ElementFilter Rule;
  public ICollection<ElementId> GetCategories()=>Categories;public ElementFilter GetElementFilter()=>Rule;
 }
}
namespace Autodesk.Revit.DB.ExtensibleStorage
{
 public enum AccessLevel{Public}
 public class Field{public string Name;}
 public class Schema
 {
  public Guid Id;private static Dictionary<Guid,Schema> all=new Dictionary<Guid,Schema>();
  public static Schema Lookup(Guid id)=>all.ContainsKey(id)?all[id]:null;
  public Field GetField(string name)=>new Field{Name=name};public static Schema Make(Guid id){return all[id]=new Schema{Id=id};}
 }
 public class SchemaBuilder
 {
  private Guid id;public SchemaBuilder(Guid value){id=value;}public void SetSchemaName(string name){}public void SetReadAccessLevel(AccessLevel level){}public void SetWriteAccessLevel(AccessLevel level){}public void AddSimpleField(string name,Type type){}public Schema Finish()=>Schema.Make(id);
 }
 public class Entity
 {
  public Schema Schema;private Dictionary<string,object> values=new Dictionary<string,object>();public Entity(Schema schema){Schema=schema;}
  public bool IsValid()=>Schema!=null;public void Set<T>(Field field,T value){values[field.Name]=value;}public T Get<T>(Field field)=>(T)values[field.Name];
 }
}
internal static class FinishFilterOwnershipTests
{
 private static int count;private static void Check(bool value,string label){if(!value)throw new Exception(label);count++;}
 private static ParameterFilterElement Filter(Document doc,string name,int parameter=10,int category=1)
 {var rules=new ElementParameterFilter();rules.Rules.Add(new FilterRule(parameter));return new ParameterFilterElement{Document=doc,Name=name,Categories=new List<ElementId>{new ElementId(category)},Rule=rules};}
 public static void Main()
 {
  var doc=new Document();doc.Elements[10]=new ParameterElement{Name="ADSK_Группирование"};doc.Elements[11]=new ParameterElement{Name="Другой параметр"};
  const string legacy="_ARV_finish_123_101_ABCDEF012345";
  Check(FinishFilterOwnership.IsFinishCheck(Filter(doc,legacy)),"legacy ARV filter recognized");
  Check(FinishFilterOwnership.IsFinishCheck(Filter(doc,legacy+" (2)")),"legacy conflict suffix recognized");
  Check(!FinishFilterOwnership.IsFinishCheck(Filter(doc,"Мой фильтр")),"custom filter using same parameter preserved");
  Check(!FinishFilterOwnership.IsFinishCheck(Filter(doc,legacy,11)),"other parameter preserved");
  Check(!FinishFilterOwnership.IsFinishCheck(Filter(doc,legacy,10,99)),"other category preserved");
  var renamed=Filter(doc,"Переименован владельцем");FinishFilterOwnership.Mark(renamed,"finish-values");Check(FinishFilterOwnership.IsFinishCheck(renamed),"tagged renamed ARV filter recognized");
  var outlines=Filter(doc,"_ARV_wall_outline_123");FinishFilterOwnership.Mark(outlines,"wall-outlines:view-1");Check(!FinishFilterOwnership.IsFinishCheck(outlines),"wall-outline filter is not reset by value-coloring command");
  var mixed=Filter(doc,legacy);mixed.Rule=new LogicalOrFilter{Filters=new List<ElementFilter>{Filter(doc,legacy).Rule,Filter(doc,legacy,11).Rule}};Check(!FinishFilterOwnership.IsFinishCheck(mixed),"legacy mixed unrelated rule preserved");
  var blank=Filter(doc,legacy);blank.Categories.Clear();Check(!FinishFilterOwnership.IsFinishCheck(blank),"empty category legacy filter not guessed");
  Check(!FinishFilterOwnership.IsFinishCheck(Filter(doc,"_ARV_finish_manual")),"prefix alone is insufficient to delete");
  var arm=Filter(doc,"_ARV_rh_Вид План_К-1_Арм",-11,9);
  Check(FinishFilterOwnership.IsRebarHostCheck(arm),"legacy reinforcement filter recognized");
  Check(FinishFilterOwnership.IsRebarHostCheck(Filter(doc,"_ARV_rh_Вид План_К-1_Основа",-10,1)),"legacy host filter recognized");
  Check(!FinishFilterOwnership.IsRebarHostCheck(Filter(doc,legacy)),"finish filter preserved by reinforcement reset");
  Check(!FinishFilterOwnership.IsRebarHostCheck(Filter(doc,arm.Name,11,9)),"similar name with unrelated rule preserved");
  Check(!FinishFilterOwnership.IsRebarHostCheck(Filter(doc,arm.Name,-11,3)),"similar name with unrelated category preserved");
  Check(!FinishFilterOwnership.IsRebarHostCheck(Filter(doc,"_ARV_rh_Вид manual",-11,9)),"prefix alone insufficient for reinforcement reset");
  var nested=Filter(doc,arm.Name,-11,9);nested.Rule=new LogicalOrFilter{Filters=new List<ElementFilter>{arm.Rule,Filter(doc,arm.Name,11,9).Rule}};
  Check(FinishFilterOwnership.IsRebarHostCheck(nested),"legacy combined native and custom branches recognized");
  var renamedArm=Filter(doc,"Переименованная проверка основы",-11,9);FinishFilterOwnership.Mark(renamedArm,"rebar-host");
  Check(FinishFilterOwnership.IsRebarHostCheck(renamedArm),"renamed tagged reinforcement filter recognized");
  Check(!FinishFilterOwnership.IsFinishCheck(renamedArm),"finish reset leaves tagged reinforcement filter intact");
  Console.WriteLine("PASS: "+count+" filter-ownership checks against API doubles. No Revit execution.");
 }
}
