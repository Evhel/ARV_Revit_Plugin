using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;

namespace CopyViewsWithRename
{
    [Transaction(TransactionMode.Manual)]
    public class RenameCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument ui; Document doc;
                if (!RevitSupport.TryProject(data, out ui, out doc)) return Result.Cancelled;
                var selectedIds = ui.Selection.GetElementIds();
                var selected = selectedIds.Select(doc.GetElement).OfType<View>().Where(v => !v.IsTemplate)
                    .OrderBy(v => v.Name, Algorithms.NameComparer).ToList();
                if (selected.Count == 0)
                {
                    TaskDialog.Show("ARV — Переименовать", "Выберите виды или листы в диспетчере проекта (Ctrl / Shift) и запустите команду снова. Шаблоны видов не обрабатываются.");
                    return Result.Cancelled;
                }
                var all = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().ToList();
                var window = new RenameWindow(selected, all, selectedIds.Count - selected.Count);
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = data.Application.MainWindowHandle };
                if (window.ShowDialog() != true) return Result.Cancelled;
                var rows = window.Rows;
                var changes = selected.Select((view, i) => new { View = view, Row = rows[i] })
                    .Where(x => x.Row.Before != x.Row.After).ToList();
                if (changes.Count == 0) return Result.Cancelled;
                using (var transaction = new Transaction(doc, "ARV — Переименовать виды и листы"))
                {
                    transaction.Start();
                    try
                    {
                        // Vacate names first: A -> AA and AA -> AAA must not depend on selection order.
                        var used = new HashSet<string>(all.Select(v => v.Name).Concat(all.OfType<ViewSheet>().Select(v => v.SheetNumber))
                            .Concat(rows.Select(r => r.After)), StringComparer.OrdinalIgnoreCase);
                        foreach (var change in changes.Where(x => x.Row.Scope != "sheet-name"))
                        {
                            string temp;
                            do { temp = "ARV_RENAME_" + Guid.NewGuid().ToString("N"); } while (!used.Add(temp));
                            Set(change.View, temp, window.SheetNumbers);
                        }
                        foreach (var change in changes)
                        {
                            try
                            {
                                Set(change.View, change.Row.After, window.SheetNumbers);
                                if (Get(change.View, window.SheetNumbers) != change.Row.After)
                                    throw new InvalidOperationException("Revit изменил записанное значение.");
                            }
                            catch (Exception ex) { throw new InvalidOperationException("«" + change.Row.Before + "»: " + ex.Message, ex); }
                        }
                        RevitSupport.Commit(transaction);
                    }
                    catch
                    {
                        if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                        throw;
                    }
                }
                TaskDialog.Show("ARV — Переименовать", "Переименовано: " + changes.Count + ". Без изменений: " + (rows.Count - changes.Count) + ".");
                return Result.Succeeded;
            }
            catch (Exception ex) { message = ex.Message; return Result.Failed; }
        }

        internal static string Get(View view, bool numbers)
        {
            var sheet = view as ViewSheet;
            return numbers && sheet != null ? sheet.SheetNumber : view.Name;
        }

        private static void Set(View view, string value, bool numbers)
        {
            var sheet = view as ViewSheet;
            if (numbers && sheet != null) sheet.SheetNumber = value;
            else view.Name = value;
        }
    }
}
