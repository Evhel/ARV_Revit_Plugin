using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.Attributes;
using ARV.Common;
namespace ARV.LayerFlag
{
    [Transaction(TransactionMode.Manual)]
    public sealed class UpdateFlagsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)
        {
            try
            {
                UIDocument ui; Document doc;
                if (!RevitSupport.TryProject(data,out ui,out doc)) return Result.Cancelled;
                FlagFamily.EnsureLoaded(doc);
                var all = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToList();
                var flags = all.Where(FlagBindings.Has).OrderBy(f=>f.Id.GetIdValue()).ToList();
                int legacy = all.Count(f=>f.Symbol.Family.Name.StartsWith("ARV_Флажок",StringComparison.Ordinal) && !FlagBindings.Has(f));
                if (flags.Count == 0)
                {
                    TaskDialog.Show("ARV — Обновить флажки", "Нет флажков с сохранённой связью. Флажки предыдущих выпусков нужно один раз создать заново командой «Флажок»." );
                    return Result.Cancelled;
                }
                var settings = SettingsStore.Read(doc);
                var preparedByFamily = new Dictionary<string,PreparedFamily>(StringComparer.Ordinal);
                var familyErrors = new Dictionary<string,string>(StringComparer.Ordinal);
                // Каждый существующий флажок сохраняет своё семейство, независимо от настройки новых.
                foreach (var name in flags.Select(flag=>flag.Symbol.Family.Name).Distinct(StringComparer.Ordinal))
                {
                    bool compact;
                    if (!FlagTextFormat.TryGetCompact(name,out compact)) continue;
                    try { preparedByFamily[name] = FlagFamily.GetLoaded(doc,compact,name); }
                    catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException) { throw; }
                    catch (Exception ex) { familyErrors[name] = ex.Message; }
                }
                var errors = new List<string>(); int updated = 0;
                using (var tx = new Transaction(doc,"ARV — Обновить флажки"))
                {
                    tx.Start();
                    foreach (var flag in flags)
                    {
                        using (var item = new SubTransaction(doc))
                        {
                            item.Start();
                            try
                            {
                                string name = flag.Symbol.Family.Name; PreparedFamily prepared; string familyError;
                                if (familyErrors.TryGetValue(name,out familyError)) throw new InvalidOperationException(familyError);
                                if (!preparedByFamily.TryGetValue(name,out prepared)) throw new InvalidOperationException("Этот флажок создан другим семейством. Прежняя выноска сохранена.");
                                var binding = FlagBindings.Read(flag);
                                var sources = FlagBindings.Sources(doc,binding);
                                if (sources.Any(source=>source.Link!=null)) throw new InvalidOperationException("Источники из связей больше не поддерживаются. Прежний флажок сохранён; создайте новый по элементам текущей модели.");
                                var view = doc.GetElement(flag.OwnerViewId) as View;
                                if (view == null || view.IsTemplate) throw new InvalidOperationException("Нет редактируемого вида флажка.");
                                var anchor = FlagBindings.Anchor(flag,binding);
                                var plan = FlagPlanner.Create(doc,view,sources,anchor,settings);
                                FlagLayout.Fill(doc,view,flag,prepared,plan.Rows,anchor);
                                FlagLayout.Orient(doc,view,flag,anchor,plan);
                                doc.Regenerate(); FlagBindings.Write(flag,sources,anchor);
                                if (item.Commit()!=TransactionStatus.Committed) throw new InvalidOperationException("Revit не подтвердил обновление.");
                                updated++;
                            }
                            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { throw; }
                            catch (Exception ex)
                            {
                                if (item.GetStatus()==TransactionStatus.Started && item.RollBack()!=TransactionStatus.RolledBack) throw;
                                errors.Add("Флажок ["+flag.Id.GetIdValue()+"]: "+ex.Message);
                            }
                        }
                    }
                    RevitSupport.Commit(tx);
                }
                var dialog = new TaskDialog("ARV — Обновить флажки") {
                    MainInstruction="Обновлено: "+updated+". Пропущено: "+errors.Count+".",
                    MainContent=legacy>0 ? "Без сохранённой связи: "+legacy+". Старые флажки нужно один раз создать заново; их значения не менялись." : "Данные перечитаны из исходных элементов с текущими настройками флажка."
                };
                if (errors.Count>0) dialog.ExpandedContent=string.Join("\n",errors);
                dialog.Show(); return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex) { message=ex.Message; return Result.Failed; }
        }
    }
}
