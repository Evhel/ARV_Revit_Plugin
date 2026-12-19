using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
namespace Autodesk.Revit.Exceptions{public class RegenerationFailedException:Exception{public RegenerationFailedException():base("regeneration failed") {}}}
namespace Autodesk.Revit.UI{public enum Result{Succeeded,Cancelled,Failed}}
namespace Autodesk.Revit.DB
{
    public enum BuiltInCategory{OST_Rooms=1,OST_Walls=2,OST_Ceilings=3,OST_Floors=4}
    public enum BuiltInParameter{CURVE_ELEM_LENGTH,HOST_AREA_COMPUTED}
    public enum StorageType{None,Integer,Double,String,ElementId}
    public enum TransactionStatus{Uninitialized,Started,Committed,RolledBack}
    public sealed class ElementId
    {
        public int IntegerValue;public ElementId(int value){IntegerValue=value;}public static readonly ElementId InvalidElementId=new ElementId(-1);
        public static bool operator ==(ElementId a,ElementId b){return ReferenceEquals(a,b)||!ReferenceEquals(a,null)&&!ReferenceEquals(b,null)&&a.IntegerValue==b.IntegerValue;}
        public static bool operator !=(ElementId a,ElementId b){return !(a==b);}public override bool Equals(object value){return this==value as ElementId;}public override int GetHashCode(){return IntegerValue;}public override string ToString(){return IntegerValue.ToString();}
    }
    public sealed class Category
    {
        public ElementId Id;public static implicit operator Category(BuiltInCategory value){return new Category{Id=new ElementId((int)value)};}
        public static bool operator ==(Category a,BuiltInCategory b){return !ReferenceEquals(a,null)&&a.Id.IntegerValue==(int)b;}
        public static bool operator !=(Category a,BuiltInCategory b){return !(a==b);}public override bool Equals(object o){return ReferenceEquals(this,o);}public override int GetHashCode(){return Id.IntegerValue;}
    }
    public sealed class Definition{public string Name;}
    public class Element
    {
        static readonly Dictionary<string,int> ids=new Dictionary<string,int>();
        public ElementId Id,TypeId=ElementId.InvalidElementId,LevelId=ElementId.InvalidElementId;public string Name,UniqueId;public Document Document;public Category Category;
        public Dictionary<string,Parameter> Parameters=new Dictionary<string,Parameter>(StringComparer.Ordinal);
        public Parameter LookupParameter(string name){Document.Lookups++;if(this is ElementType&&name=="ВО_Описание")Document.DescriptionReads++;Parameter p;return Parameters.TryGetValue(name,out p)?p:null;}
        public IList<Parameter> GetParameters(string name){return Parameters.Values.Where(p=>p.Definition!=null&&p.Definition.Name==name).ToList();}
        public ElementId GetTypeId(){Document.TypeIdReads++;return TypeId;}
        public Parameter get_Parameter(BuiltInParameter p){Document.AreaReads++;Parameter value;return Parameters.TryGetValue(p==BuiltInParameter.HOST_AREA_COMPUTED?"Area":"Length",out value)?value:null;}
        public Parameter get_Parameter(Guid guid){return Parameters.Values.FirstOrDefault(p=>p.Shared&&p.GuidValue==guid);}
        public void Add(string name,object value,StorageType storage=StorageType.String)
        {
            int id;if(!ids.TryGetValue(name,out id)){id=ids.Count+1000;ids.Add(name,id);}
            Parameters[name]=new Parameter{Owner=this,Value=value,StorageType=storage,Name=name,Id=new ElementId(id),Definition=new Definition{Name=name}};
        }
    }
    public class ElementType:Element{}
    public class Wall:Element{}
    public class Floor:Element{}
    public class Level:Element{public double Elevation;}
    public class SpatialElement:Element{}
    public class Parameter
    {
        public Element Owner;public Element Element{get{return Owner;}}public ElementId Id;public Definition Definition;public string Name;public object Value;public StorageType StorageType;public bool IsReadOnly,Reject,IgnoreSet,Shared;public Guid GuidValue;
        public bool IsShared{get{Owner.Document.KeyReads++;return Shared;}}public Guid GUID{get{return GuidValue;}}
        public bool HasValue{get{return Value!=null;}}public string AsString(){return (string)Value;}public string AsValueString(){return Convert.ToString(Value,System.Globalization.CultureInfo.CurrentCulture);}public double AsDouble(){return (double)Value;}
        public int AsInteger(){return (int)Value;}public bool Set(int value){return Write(value);}public bool Set(string value){return Write(value);}public bool Set(double value){return Write(value);}
        bool Write(object value){if(IsReadOnly)throw new InvalidOperationException("readonly");if(Reject)return false;if(IgnoreSet)return true;Owner.Document.Writes++;Value=value;return true;}
    }
    public class Document
    {
        public readonly List<Element> Elements=new List<Element>();public List<Element> Selected=new List<Element>(),Picked=new List<Element>();public bool FailCommit,FailRegeneration;public int FailSubAt;
        public long Lookups,DescriptionReads,TypeReads,TypeIdReads,AreaReads,Writes,Collectors,KeyReads,ExplicitRegenerations,AutomaticRegenerations,SubCommits;
        public T Add<T>(T value) where T:Element{value.Document=this;if(value.UniqueId==null)value.UniqueId="E"+value.Id.IntegerValue;Elements.Add(value);return value;}
        public Element GetElement(ElementId id){TypeReads++;return Elements.FirstOrDefault(e=>e.Id==id);}
        public void Regenerate(){ExplicitRegenerations++;if(FailRegeneration)throw new Autodesk.Revit.Exceptions.RegenerationFailedException();}
        public void Reset(){Lookups=DescriptionReads=TypeReads=TypeIdReads=AreaReads=Writes=Collectors=KeyReads=ExplicitRegenerations=AutomaticRegenerations=SubCommits=0;}
    }
    public class FilteredElementCollector:IEnumerable<Element>
    {
        readonly Document document;BuiltInCategory? category;Type type;
        public FilteredElementCollector(Document doc){document=doc;doc.Collectors++;}public FilteredElementCollector OfCategory(BuiltInCategory c){category=c;return this;}public FilteredElementCollector OfClass(Type t){type=t;return this;}public FilteredElementCollector WhereElementIsNotElementType(){return this;}
        public IEnumerator<Element> GetEnumerator(){return document.Elements.Where(e=>!(e is ElementType)&&(!category.HasValue||e.Category==category.Value)&&(type==null||type.IsInstanceOfType(e))).GetEnumerator();}IEnumerator IEnumerable.GetEnumerator(){return GetEnumerator();}
    }
    public class Transaction:IDisposable
    {
        protected readonly Document doc;readonly Dictionary<Parameter,object> before;protected TransactionStatus status;
        public Transaction(Document document,string name){doc=document;before=doc.Elements.SelectMany(e=>e.Parameters.Values).ToDictionary(p=>p,p=>p.Value);}
        public TransactionStatus Start(){return status=TransactionStatus.Started;}public TransactionStatus GetStatus(){return status;}
        public virtual TransactionStatus Commit(){if(doc.FailCommit){RollBack();return status;}doc.AutomaticRegenerations++;if(doc.FailRegeneration){RollBack();throw new Autodesk.Revit.Exceptions.RegenerationFailedException();}return status=TransactionStatus.Committed;}
        public TransactionStatus RollBack(){foreach(var item in before)item.Key.Value=item.Value;return status=TransactionStatus.RolledBack;}
        public void Dispose(){if(status==TransactionStatus.Started)RollBack();}
    }
    public class SubTransaction:Transaction
    {
        public SubTransaction(Document document):base(document,""){}
        public override TransactionStatus Commit(){doc.SubCommits++;if(doc.FailSubAt==doc.SubCommits){RollBack();return GetStatus();}return status=TransactionStatus.Committed;}
    }
}
namespace Autodesk.Revit.DB.Architecture{public class Room:Autodesk.Revit.DB.SpatialElement{public string Number{get;set;}public double Area{get;set;}}}
namespace ARV.Productivity
{
    public sealed class WFParameter{public string Key{get;set;}public string Name{get;set;}}
    public sealed class WFChoice{public string Uid{get;set;}public string Name{get;set;}}
    public class FloorScheduleWindow
    {
        public static FloorScheduleOptions NextOptions;public static FloorScheduleCatalog LastCatalog;public static bool Accepted=true;
        public FloorScheduleWindow(FloorScheduleCatalog catalog){LastCatalog=catalog;}public FloorScheduleOptions Options{get{return NextOptions;}}public bool Show(IntPtr owner){return Accepted;}
    }
}
