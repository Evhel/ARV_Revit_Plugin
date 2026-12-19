using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
namespace Autodesk.Revit.DB
{
    public enum BuiltInCategory{OST_Rooms,OST_Walls,OST_Ceilings}
    public enum BuiltInParameter{CURVE_ELEM_LENGTH}
    public enum StorageType{None,Integer,Double,String,ElementId}
    public sealed class ElementId
    {
        public int IntegerValue;public ElementId(int value){IntegerValue=value;}
        public static readonly ElementId InvalidElementId=new ElementId(-1);
        public static bool operator ==(ElementId a,ElementId b){return ReferenceEquals(a,b)||!ReferenceEquals(a,null)&&!ReferenceEquals(b,null)&&a.IntegerValue==b.IntegerValue;}
        public static bool operator !=(ElementId a,ElementId b){return !(a==b);}
        public override bool Equals(object value){return this==value as ElementId;}
        public override int GetHashCode(){return IntegerValue;}public override string ToString(){return IntegerValue.ToString();}
    }
    public class Element
    {
        public ElementId Id,TypeId=ElementId.InvalidElementId;public string Name;public Document Document;public BuiltInCategory Category;
        public Dictionary<string,Parameter> Parameters=new Dictionary<string,Parameter>(StringComparer.Ordinal);
        public Parameter LookupParameter(string name)
        {
            Document.Lookups++;
            if(this is ElementType){if(name=="ВО_Описание")Document.DescriptionReads++;if(name=="Группа модели"||name=="Группа"||name=="Model Group")Document.GroupReads++;}
            if(name=="ADSK_Группирование")Document.GroupingReads++;
            Parameter p;return Parameters.TryGetValue(name,out p)?p:null;
        }
        public IList<Parameter> GetParameters(string name){Parameter p;return Parameters.TryGetValue(name,out p)?new List<Parameter>{p}:new List<Parameter>();}
        public ElementId GetTypeId(){return TypeId;}
        public Parameter get_Parameter(BuiltInParameter p){Document.LengthReads++;Parameter value;return Parameters.TryGetValue("Length",out value)?value:null;}
        public void Add(string name,object value,StorageType storage=StorageType.String){Parameters[name]=new Parameter{Owner=this,Value=value,StorageType=storage,Name=name};}
    }
    public class ElementType:Element{}
    public class Parameter
    {
        public Element Owner;public string Name;public object Value;public StorageType StorageType;public bool IsReadOnly,Reject;public bool HasValue{get{return Value!=null;}}
        public string AsString(){return (string)Value;}public string AsValueString(){return Convert.ToString(Value,System.Globalization.CultureInfo.CurrentCulture);}
        public double AsDouble(){if(Name=="Площадь"||Name=="Area")Owner.Document.AreaReads++;return (double)Value;}
        public int AsInteger(){return (int)Value;}public bool Set(int value){return Write(value);}public bool Set(string value){return Write(value);}public bool Set(double value){return Write(value);}
        bool Write(object value){if(IsReadOnly)throw new InvalidOperationException("readonly");if(Reject)return false;Owner.Document.Writes++;Value=value;return true;}
    }
    public class Document
    {
        public readonly List<Element> Elements=new List<Element>();public long Lookups,GroupingReads,GroupReads,DescriptionReads,TypeReads,AreaReads,LengthReads,Writes,Collectors;
        public T Add<T>(T value) where T:Element{value.Document=this;Elements.Add(value);return value;}
        public Element GetElement(ElementId id){TypeReads++;return Elements.FirstOrDefault(e=>e.Id==id);}
        public void Reset(){Lookups=GroupingReads=GroupReads=DescriptionReads=TypeReads=AreaReads=LengthReads=Writes=Collectors=0;}
    }
    public class FilteredElementCollector:IEnumerable<Element>
    {
        readonly Document document;BuiltInCategory category;
        public FilteredElementCollector(Document doc){document=doc;doc.Collectors++;}
        public FilteredElementCollector OfCategory(BuiltInCategory c){category=c;return this;}
        public FilteredElementCollector WhereElementIsNotElementType(){return this;}
        public IEnumerator<Element> GetEnumerator(){return document.Elements.Where(e=>!(e is ElementType)&&e.Category==category).GetEnumerator();}
        IEnumerator IEnumerable.GetEnumerator(){return GetEnumerator();}
    }
    public static class UnitTypeId{public const int SquareMeters=1;}
    public static class UnitUtils{public static double ConvertFromInternalUnits(double value,int unit){return value*.09290304;}}
}
namespace Autodesk.Revit.DB.Architecture
{
    public class Room:Autodesk.Revit.DB.Element{public string Number{get;set;}}
}
