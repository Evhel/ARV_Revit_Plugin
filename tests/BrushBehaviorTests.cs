using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using ARV.Productivity;
namespace Autodesk.Revit.Attributes
{
 public enum TransactionMode{Manual}
 public class TransactionAttribute:Attribute{public TransactionAttribute(TransactionMode mode){}}
}
namespace Autodesk.Revit.UI
{
 public enum Result{Succeeded,Failed,Cancelled}
 public class UIDocument{public Selection.Selection Selection=new Selection.Selection();}
}
namespace Autodesk.Revit.UI.Selection
{
 public enum ObjectType{Element}
 public class Reference{public ElementId ElementId;public Reference(Element e){ElementId=e.Id;}}
 public class Selection
 {
  public Element Source;public List<Element> Targets=new List<Element>();
  public Reference PickObject(ObjectType kind,ARV.Productivity.ElementFilter filter,string prompt){if(!filter.Test(Source))throw new Exception("invalid source");return new Reference(Source);}
  public IList<Reference> PickObjects(ObjectType kind,ARV.Productivity.ElementFilter filter,string prompt)=>Targets.Where(filter.Test).Select(e=>new Reference(e)).ToList();
 }
}
namespace Autodesk.Revit.Exceptions{public class RegenerationFailedException:Exception{}}
namespace Autodesk.Revit.DB
{
 public enum FailureSeverity{Warning,Error}
 public enum FailureProcessingResult{Continue}
 public class FailureDefinitionId{public int Value;public FailureDefinitionId(int value){Value=value;}}
 public static class BuiltInFailures{public static class GeneralFailures{public static readonly FailureDefinitionId DuplicateValue=new FailureDefinitionId(1);}}
 public class FailureMessageAccessor
 {public FailureSeverity Severity=FailureSeverity.Warning;public FailureDefinitionId Id=BuiltInFailures.GeneralFailures.DuplicateValue;public string Text;public FailureSeverity GetSeverity()=>Severity;public FailureDefinitionId GetFailureDefinitionId()=>Id;public string GetDescriptionText()=>Text;}
 public class FailuresAccessor
 {public List<FailureMessageAccessor> Messages=new List<FailureMessageAccessor>();public List<FailureMessageAccessor> Deleted=new List<FailureMessageAccessor>();public IList<FailureMessageAccessor> GetFailureMessages()=>Messages;public void DeleteWarning(FailureMessageAccessor message){Deleted.Add(message);}}
 public interface IFailuresPreprocessor{FailureProcessingResult PreprocessFailures(FailuresAccessor accessor);}
 public class FailureHandlingOptions{public IFailuresPreprocessor Processor;public FailureHandlingOptions SetFailuresPreprocessor(IFailuresPreprocessor processor){Processor=processor;return this;}}
 public class Transaction{public FailureHandlingOptions Options=new FailureHandlingOptions();public FailureHandlingOptions GetFailureHandlingOptions()=>Options;public void SetFailureHandlingOptions(FailureHandlingOptions options){Options=options;}}
 public enum BuiltInParameter{ELEM_TYPE_PARAM=-1,ELEM_FAMILY_AND_TYPE_PARAM=-2,WALL_KEY_REF_PARAM=-3}
 public enum StorageType{None,String,Integer,Double,ElementId}
 public enum TransactionStatus{Started,Committed,RolledBack}
 public class ElementId
 {
  public int IntegerValue;public ElementId(int value){IntegerValue=value;}
  public static readonly ElementId InvalidElementId=new ElementId(-999);
  public static bool operator==(ElementId a,ElementId b)=>ReferenceEquals(a,b)||!ReferenceEquals(a,null)&&!ReferenceEquals(b,null)&&a.IntegerValue==b.IntegerValue;
  public static bool operator!=(ElementId a,ElementId b)=>!(a==b);
  public override bool Equals(object value)=>value is ElementId id&&this==id;
  public override int GetHashCode()=>IntegerValue;public override string ToString()=>IntegerValue.ToString();
 }
 public class Definition{public string Name;public string GetDataType()=>"text";}
 public class Parameter
 {
  public Definition Definition;public ElementId Id;public Guid GUID;public bool IsShared,IsReadOnly,HasValue=true,CanClear;
  public StorageType StorageType;public object Value;
  public Parameter(int id,string name,StorageType type,object value){Id=new ElementId(id);Definition=new Definition{Name=name};StorageType=type;Value=value;}
  public string AsString()=>Value as string;public int AsInteger()=>Convert.ToInt32(Value);public double AsDouble()=>Convert.ToDouble(Value);public ElementId AsElementId()=>(ElementId)Value;
  private bool Write(object value){if(IsReadOnly)throw new Exception("read only");Value=value;HasValue=true;return true;}
  public bool Set(string value)=>Write(value);public bool Set(int value)=>Write(value);public bool Set(double value)=>Write(value);public bool Set(ElementId value)=>Write(value);
  public bool ClearValue(){if(!CanClear)throw new InvalidOperationException("cannot clear");Value=null;HasValue=false;return true;}
 }
 public class Category{public ElementId Id=new ElementId(42);public string Name="Стены";}
 public class Element
 {
  public ElementId Id,Type;public Category Category=new Category();public string Name="sample";public List<Parameter> Parameters=new List<Parameter>();
  public Element(int id,int type){Id=new ElementId(id);Type=new ElementId(type);}
  public ElementId GetTypeId()=>Type;public bool IsValidType(ElementId id)=>true;
  public ElementId ChangeTypeId(ElementId id){Type=id;get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM)?.Set(0);return ElementId.InvalidElementId;}
  public Parameter get_Parameter(BuiltInParameter id)=>Parameters.FirstOrDefault(p=>p.Id.IntegerValue==(int)id);
  public Parameter get_Parameter(Guid guid)=>Parameters.FirstOrDefault(p=>p.IsShared&&p.GUID==guid);
  public Parameter get_Parameter(Definition definition)=>Parameters.FirstOrDefault(p=>p.Definition.Name==definition.Name);
 }
 public class Wall:Element{public Wall(int id,int type):base(id,type){}}
 public class Document
 {
  public Dictionary<int,Element> Elements=new Dictionary<int,Element>();
  public Element GetElement(Reference reference)=>GetElement(reference.ElementId);
  public Element GetElement(ElementId id)=>Elements[id.IntegerValue];public void Regenerate(){}
 }
 public class SubTransaction:IDisposable
 {
  private TransactionStatus status;public SubTransaction(Document doc){}public void Start(){status=TransactionStatus.Started;}
  public TransactionStatus Commit(){return status=TransactionStatus.Committed;}public void RollBack(){status=TransactionStatus.RolledBack;}
  public TransactionStatus GetStatus()=>status;public void Dispose(){}
 }
}
namespace ARV.Productivity
{
 public class ElementFilter{private Func<Element,bool> test;public ElementFilter(Func<Element,bool> value){test=value;}public bool Test(Element element)=>test(element);}
 public abstract class ToolCommand
 {
  protected Document Doc;protected UIDocument Ui;protected List<string> Warnings=new List<string>();public List<string> Errors=new List<string>();
  protected virtual void ConfigureFailures(Transaction transaction){}
  protected abstract Result Run();public Result ExecuteTest(Document doc,UIDocument ui){Doc=doc;Ui=ui;return Run();}
  public int WarningCount=>Warnings.Count;
  protected bool Model(Element element)=>true;
  protected void Set(Parameter p,int value){p.Set(value);}
  protected Result Batch(string title,IEnumerable<Element> targets,Action<Element> action,bool silentSuccess=false){foreach(var e in targets)try{action(e);}catch(Exception ex){Errors.Add(ex.Message);}return Result.Succeeded;}
 }
}
internal static class BrushBehaviorTests
{
 static int checks;static void Check(bool value,string label){if(!value)throw new Exception(label);checks++;}
 static Parameter P(int id,string name,StorageType type,object value)=>new Parameter(id,name,type,value);
 public static void Main()
 {
  var source=new Wall(1,100);source.Parameters.AddRange(new[]{P(-3,"Линия привязки",StorageType.Integer,5),P(-1,"Тип",StorageType.ElementId,new ElementId(100)),P(1,"Текст",StorageType.String,"новый"),P(2,"Пустой",StorageType.String,""),P(3,"Число",StorageType.Double,12d),P(4,"Ссылка",StorageType.ElementId,new ElementId(55)),P(5,"Только чтение",StorageType.Integer,77),P(6,"Нет числового значения",StorageType.Double,null)});
  source.Parameters.Last().HasValue=false;
  var target=new Wall(2,200);target.Parameters.AddRange(new[]{P(-3,"Линия привязки",StorageType.Integer,3),P(-1,"Тип",StorageType.ElementId,new ElementId(200)),P(1,"Текст",StorageType.String,"старый"),P(2,"Пустой",StorageType.String,"очистить"),P(3,"Число",StorageType.Double,1d),P(4,"Ссылка",StorageType.ElementId,new ElementId(66)),P(5,"Только чтение",StorageType.Integer,88),P(6,"Нет числового значения",StorageType.Double,9d)});
  target.Parameters.Single(p=>p.Id.IntegerValue==5).IsReadOnly=true;
  var doc=new Document();doc.Elements.Add(1,source);doc.Elements.Add(2,target);
  var ui=new UIDocument();ui.Selection.Source=source;ui.Selection.Targets.AddRange(new[]{target,target});
  var command=new ParameterBrushCommand();command.ExecuteTest(doc,ui);
  Check(command.Errors.Count==0,"valid target does not fail because one parameter is readonly");
  Check(target.GetTypeId()==source.GetTypeId(),"type copied without settings UI");
  Check(target.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM).AsInteger()==3,"wall reference restored after type changes it");
  Check(target.Parameters.Single(p=>p.Id.IntegerValue==1).AsString()=="новый","editable text copied automatically");
  Check(target.Parameters.Single(p=>p.Id.IntegerValue==2).AsString()=="","empty source text clears target");
  Check(target.Parameters.Single(p=>p.Id.IntegerValue==3).AsDouble()==12,"editable numeric copied");
  Check(target.Parameters.Single(p=>p.Id.IntegerValue==4).AsElementId()==new ElementId(55),"reference copied");
  Check(target.Parameters.Single(p=>p.Id.IntegerValue==5).AsInteger()==88,"readonly target preserved");
  Check(target.Parameters.Single(p=>p.Id.IntegerValue==6).AsDouble()==9,"unset numeric source does not silently become zero");
  Check(command.WarningCount==1,"skips grouped per unique target");
  Check(source.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM).AsInteger()==5,"sample unchanged");
  var failures=new FailuresAccessor();
  var mark=new FailureMessageAccessor{Text="Элементы имеют повторяющиеся значения «Марка»."};
  var english=new FailureMessageAccessor{Text="Elements have duplicate \"Mark\" values."};
  var otherParameter=new FailureMessageAccessor{Text="Элементы имеют повторяющиеся значения «Другой параметр»."};
  var error=new FailureMessageAccessor{Text=mark.Text,Severity=FailureSeverity.Error};
  var otherId=new FailureMessageAccessor{Text=mark.Text,Id=new FailureDefinitionId(2)};
  failures.Messages.AddRange(new[]{mark,english,otherParameter,error,otherId});
  new BrushDuplicateMarkWarnings().PreprocessFailures(failures);
  Check(failures.Deleted.Count==2&&failures.Deleted.Contains(mark)&&failures.Deleted.Contains(english),"only Mark duplicate warnings suppressed, errors and other warnings retained");
  Console.WriteLine("PASS: "+checks+" actual brush-command checks against API doubles. No Revit execution.");
 }
}
