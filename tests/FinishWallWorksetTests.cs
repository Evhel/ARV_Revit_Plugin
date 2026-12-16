using System;
using System.Collections.Generic;
using ARV.Productivity;
namespace Autodesk.Revit.DB
{
    public enum WorksetKind { UserWorkset, OtherWorkset }
    public enum BuiltInParameter { ELEM_PARTITION_PARAM }
    public enum StorageType { Integer, String }
    public class WorksetId { public int IntegerValue; public WorksetId(int id){IntegerValue=id;} }
    public class Workset { public string Name; public WorksetId Id; public WorksetKind Kind; }
    public class Document { public bool IsWorkshared; public List<Workset> Worksets=new List<Workset>(); }
    public class FilteredWorksetCollector:IDisposable
    {
        readonly Document doc;WorksetKind kind;
        public FilteredWorksetCollector(Document doc){this.doc=doc;}
        public FilteredWorksetCollector OfKind(WorksetKind kind){this.kind=kind;return this;}
        public IList<Workset> ToWorksets(){return doc.Worksets.FindAll(w=>w.Kind==kind);}
        public void Dispose(){}
    }
    public class Parameter
    {
        public bool IsReadOnly,Reject,Ignore;public StorageType StorageType=StorageType.Integer;public int Value,Calls;
        public int AsInteger(){return Value;}
        public bool Set(int value){Calls++;if(Reject)return false;if(!Ignore)Value=value;return true;}
    }
    public class Wall
    {
        public Parameter Parameter=new Parameter();
        public WorksetId WorksetId {get{return new WorksetId(Parameter.Value);}}
        public Parameter get_Parameter(BuiltInParameter id){return Parameter;}
    }
}
class FinishWallWorksetTests
{
    static int checks;
    static void Assert(bool value){checks++;if(!value)throw new Exception("Check "+checks+" failed");}
    static void Reject(Action action){bool failed=false;try{action();}catch(InvalidOperationException e){failed=e.Message.Contains(FinishWallWorkset.Name);}Assert(failed);}
    static void Main()
    {
        var doc=new Autodesk.Revit.DB.Document();
        Assert(FinishWallWorkset.Find(doc)==null);doc.IsWorkshared=true;
        Assert(FinishWallWorkset.Find(doc)==null);
        doc.Worksets.Add(new Autodesk.Revit.DB.Workset{Name=FinishWallWorkset.Name,Id=new Autodesk.Revit.DB.WorksetId(1),Kind=Autodesk.Revit.DB.WorksetKind.OtherWorkset});
        Assert(FinishWallWorkset.Find(doc)==null);
        doc.Worksets.Add(new Autodesk.Revit.DB.Workset{Name=FinishWallWorkset.Name+" ",Id=new Autodesk.Revit.DB.WorksetId(2)});
        Assert(FinishWallWorkset.Find(doc)==null);
        var unchanged=new Autodesk.Revit.DB.Wall();unchanged.Parameter.Value=7;
        FinishWallWorkset.Assign(unchanged,FinishWallWorkset.Find(doc));
        Assert(unchanged.WorksetId.IntegerValue==7&&unchanged.Parameter.Calls==0);
        unchanged.Parameter=null;FinishWallWorkset.Assign(unchanged,null);Assert(unchanged.Parameter==null);
        doc.Worksets.Add(new Autodesk.Revit.DB.Workset{Name=FinishWallWorkset.Name,Id=new Autodesk.Revit.DB.WorksetId(42)});
        var id=FinishWallWorkset.Find(doc);Assert(id.IntegerValue==42);
        var wall=new Autodesk.Revit.DB.Wall();FinishWallWorkset.Assign(wall,id);Assert(wall.WorksetId.IntegerValue==42&&wall.Parameter.Calls==1);
        FinishWallWorkset.Assign(wall,id);Assert(wall.Parameter.Calls==1);
        wall.Parameter.IsReadOnly=true;Reject(()=>FinishWallWorkset.Assign(wall,id));
        wall.Parameter=new Autodesk.Revit.DB.Parameter{StorageType=Autodesk.Revit.DB.StorageType.String};Reject(()=>FinishWallWorkset.Assign(wall,id));
        wall.Parameter=new Autodesk.Revit.DB.Parameter{Reject=true};Reject(()=>FinishWallWorkset.Assign(wall,id));
        wall.Parameter=new Autodesk.Revit.DB.Parameter{Ignore=true};Reject(()=>FinishWallWorkset.Assign(wall,id));
        wall.Parameter=null;Reject(()=>FinishWallWorkset.Assign(wall,id));
        Console.WriteLine("PASS: "+checks+" actual finish-workset helper checks against API doubles. No Revit execution.");
    }
}
