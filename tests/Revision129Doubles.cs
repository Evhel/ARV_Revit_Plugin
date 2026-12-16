using System;using System.Collections.Generic;using System.Linq;
namespace Autodesk.Revit.Exceptions {public class InvalidOperationException:Exception{}}
namespace Autodesk.Revit.DB
{
 public class ElementId{public int IntegerValue;public ElementId(int id){IntegerValue=id;}}
 public class Category{public ElementId Id;}
 public class Element{public Category Category;public ElementId Id=new ElementId(1);}
 public enum TemporaryViewMode{TemporaryViewProperties}
 public class View:Element{public bool Temporary;public bool IsInTemporaryViewMode(TemporaryViewMode mode){return Temporary;}}
 public class Document
 {public bool IsValidObject=true;public int Reads;public ProjectInfo ProjectInformation=new ProjectInfo();public Dictionary<int,Element> Elements=new Dictionary<int,Element>();public Element GetElement(ElementId id){Reads++;Element e;return Elements.TryGetValue(id.IntegerValue,out e)?e:null;}}
 public class ProjectInfo
 {public Dictionary<Guid,ExtensibleStorage.Entity> Data=new Dictionary<Guid,ExtensibleStorage.Entity>();public ExtensibleStorage.Entity GetEntity(ExtensibleStorage.Schema schema){ExtensibleStorage.Entity entity;return Data.TryGetValue(schema.Id,out entity)?entity:new ExtensibleStorage.Entity(null);}public void SetEntity(ExtensibleStorage.Entity entity){Data[entity.Schema.Id]=entity;}}
 public class Transaction:IDisposable
 {readonly Document doc;readonly Dictionary<Guid,ExtensibleStorage.Entity> saved;bool committed;public Transaction(Document d,string name){doc=d;saved=d.ProjectInformation.Data.ToDictionary(p=>p.Key,p=>p.Value.Clone());}public void Start(){}public void Commit(){committed=true;}public void Dispose(){if(!committed)doc.ProjectInformation.Data=saved;}}
}
namespace Autodesk.Revit.DB.ExtensibleStorage
{
 public enum AccessLevel{Public}
 public class Field{}
 public class Schema
 {public Guid Id;internal static Dictionary<Guid,Schema> All=new Dictionary<Guid,Schema>();public static Schema Lookup(Guid id){Schema s;return All.TryGetValue(id,out s)?s:null;}public Field GetField(string name){return new Field();}}
 public class SchemaBuilder
 {readonly Guid id;public SchemaBuilder(Guid id){this.id=id;}public void SetSchemaName(string s){}public void SetReadAccessLevel(AccessLevel a){}public void SetWriteAccessLevel(AccessLevel a){}public void AddMapField(string name,Type key,Type value){}public Schema Finish(){var s=new Schema{Id=id};Schema.All[id]=s;return s;}}
 public class Entity
 {public Schema Schema;IDictionary<string,string> values=new Dictionary<string,string>();public Entity(Schema s){Schema=s;}public bool IsValid(){return Schema!=null;}public T Get<T>(Field f){return (T)values;}public void Set<T>(Field f,T v){values=(IDictionary<string,string>)v;}public Entity Clone(){return new Entity(Schema){values=new Dictionary<string,string>(values)};}}
}
namespace ARV.Common
{public static class RevitSupport{public static bool RejectCommit;public static void Commit(Autodesk.Revit.DB.Transaction t){if(RejectCommit)throw new InvalidOperationException("rejected");t.Commit();}}}
namespace Autodesk.Revit.UI.Events{public class IdlingEventArgs:EventArgs{}}
namespace Autodesk.Revit.UI
{
 public class Selection
 {public List<Autodesk.Revit.DB.ElementId> Ids=new List<Autodesk.Revit.DB.ElementId>();public ICollection<Autodesk.Revit.DB.ElementId> GetElementIds(){return Ids.ToList();}public void SetElementIds(ICollection<Autodesk.Revit.DB.ElementId> ids){Ids=ids.ToList();}}
 public class UIDocument{public Autodesk.Revit.DB.Document Document;public Selection Selection=new Selection();}
 public class ApplicationStub{public event EventHandler DocumentSaving{add{}remove{}}public event EventHandler DocumentSavingAs{add{}remove{}}}
 public class UIApplication
 {public UIDocument ActiveUIDocument;public ApplicationStub Application=new ApplicationStub();public int Subscriptions;public event EventHandler<Events.IdlingEventArgs> Idling{add{Subscriptions++;}remove{Subscriptions--;}}}
}
