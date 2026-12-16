using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using ARV.Common;
namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed class UpdateRoomNumbersCommand:ToolCommand
    {
        private const string Title="Обновить № помещений";
        private const string ParameterName="ADSK_Группирование";
        private sealed class Change {internal Element Element;internal Parameter Parameter;internal string Number;}
        protected override Result Run()
        {
            var rooms=new FilteredElementCollector(Doc).OfClass(typeof(SpatialElement)).OfType<Room>()
                .ToDictionary(r=>r.UniqueId,r=>new RoomNumberSource{Number=r.Number,Placed=r.Location!=null&&r.Area>0});
            var candidates=new FilteredElementCollector(Doc).WhereElementIsNotElementType()
                .Where(e=>e is Wall||e is Floor||e is Ceiling).OrderBy(e=>e.Id.GetIdValue()).ToList();
            var changes=new List<Change>();var problems=new List<string>();int unchanged=0,updated=0;
            foreach(var element in candidates)
            {
                try
                {
                    var parameters=element.GetParameters(ParameterName);
                    bool linked=FinishOwnership.TryRead(element,out string uid);
                    // Unmarked ordinary structural elements with no grouping value are outside this tool.
                    if(!linked&&!parameters.Any(p=>p.StorageType==StorageType.String&&!string.IsNullOrWhiteSpace(p.AsString())))continue;
                    string reason=RoomNumberUpdateLogic.Resolve(uid,rooms,out string number);
                    if(reason!=null){problems.Add(Label(element)+reason);continue;}
                    if(parameters.Count!=1)throw new InvalidOperationException("Параметр «"+ParameterName+"» отсутствует или неоднозначен.");
                    var parameter=parameters[0];
                    if(parameter.StorageType!=StorageType.String)throw new InvalidOperationException("Параметр «"+ParameterName+"» должен быть текстовым параметром экземпляра.");
                    if(string.Equals(parameter.AsString(),number,StringComparison.Ordinal)){unchanged++;continue;}
                    if(parameter.IsReadOnly)throw new InvalidOperationException("Параметр «"+ParameterName+"» недоступен для записи.");
                    changes.Add(new Change{Element=element,Parameter=parameter,Number=number});
                }
                catch(Exception ex){problems.Add(Label(element)+ex.Message);}
            }
            if(changes.Count>0)
            {
                using(var transaction=new Transaction(Doc,"ARV — "+Title))
                {
                    transaction.Start();
                    foreach(var change in changes)
                    {
                        using(var item=new SubTransaction(Doc))
                        {
                            item.Start();
                            try
                            {
                                if(!change.Parameter.Set(change.Number))throw new InvalidOperationException("Номер не записан.");
                                Doc.Regenerate();
                                if(item.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Revit отклонил запись номера.");
                                updated++;
                            }
                            catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
                            catch(Exception ex)
                            {
                                if(item.GetStatus()==TransactionStatus.Started)item.RollBack();
                                problems.Add(Label(change.Element)+ex.Message);
                            }
                        }
                    }
                    RevitSupport.Commit(transaction);
                }
            }
            Report(Title,"Обновлено: "+updated+". Номер уже актуален: "+unchanged+". Пропущено: "+problems.Count+".\nГеометрия и фактическое расположение отделки в помещениях не проверялись.",problems);
            return Result.Succeeded;
        }
        private static string Label(Element element)=>"ID "+element.Id.GetIdValue()+" · "+element.Category?.Name+" · "+element.Name+": ";
    }
}
