using System;
using System.Collections.Generic;
namespace Autodesk.Revit.Exceptions
{
    public class ArgumentException : System.Exception {}
    public class OperationCanceledException : System.Exception {}
    public class InvalidOperationException : System.Exception {}
    public class RegenerationFailedException : InvalidOperationException {}
}
namespace Autodesk.Revit.DB.ExtensibleStorage
{
    public enum AccessLevel { Public }
    public class Field { public string Name; }
    public class Schema
    {
        public Guid Id;internal Dictionary<string,Field> Fields=new Dictionary<string,Field>();internal static Dictionary<Guid,Schema> All=new Dictionary<Guid,Schema>();
        public static Schema Lookup(Guid id)=>All.ContainsKey(id)?All[id]:null;
        public Field GetField(string name)=>Fields[name];
    }
    public class SchemaBuilder
    {
        private Schema schema;public SchemaBuilder(Guid id){schema=new Schema{Id=id};}
        public void SetSchemaName(string name){}public void SetReadAccessLevel(AccessLevel level){}public void SetWriteAccessLevel(AccessLevel level){}
        public void AddArrayField(string name,Type t){schema.Fields[name]=new Field{Name=name};}public void AddSimpleField(string name,Type t){schema.Fields[name]=new Field{Name=name};}
        public Schema Finish(){Schema.All[schema.Id]=schema;return schema;}
    }
    public class Entity
    {
        public Schema Schema;private Dictionary<string,object> fields=new Dictionary<string,object>();
        public Entity(){}public Entity(Schema schema){Schema=schema;}public bool IsValid()=>Schema!=null;
        public T Get<T>(Field field)=>(T)fields[field.Name];public void Set<T>(Field field,T value){fields[field.Name]=value;}
    }
}

