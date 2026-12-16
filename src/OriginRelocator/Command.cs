using ARV.Common;
#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace Arv.OriginRelocator
{
#if !SECTION_PROBE
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class MoveToInternalOriginCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null) { TaskDialog.Show("ARV", "Откройте проект Revit."); return Result.Cancelled; }
            Document doc = ui.Document;
            if (doc.IsFamilyDocument || doc.IsReadOnly || doc.IsModifiable)
            {
                TaskDialog.Show("ARV", "Команда работает в проекте вне режима редактирования.");
                return Result.Cancelled;
            }
            if (data.Application.Application.VersionNumber != RevitSupport.TargetYear)
            { message = "DLL предназначена для Revit " + RevitSupport.TargetYear + "."; return Result.Failed; }
            View active = doc.ActiveView;
            ViewPlan planView = active as ViewPlan;
            if (planView == null || active.IsTemplate)
            {
                TaskDialog.Show("ARV", "Откройте план этажа, потолка или инженерный план и запустите команду ещё раз.");
                return Result.Cancelled;
            }
            RelocationReport report = new RelocationReport(doc.Title);
            try
            {
                XYZ point = ui.Selection.PickPoint(ObjectSnapTypes.Intersections | ObjectSnapTypes.Endpoints |
                    ObjectSnapTypes.Nearest, "Выберите пересечение осей, которое должно оказаться во внутреннем 0,0. Esc — отмена.");
                XYZ delta = new XYZ(-point.X, -point.Y, 0);
                if (delta.GetLength() < RelocationEngine.Tolerance)
                { TaskDialog.Show("ARV", "Выбранная точка уже находится во внутреннем 0,0."); return Result.Cancelled; }

                RelocationPlan plan = RelocationPlan.Create(doc, report);
                var dialog = new RelocationWindow(delta.X * 304.8, delta.Y * 304.8,
                    plan.Models.Count, plan.ModelRoots.Count, plan.Views.Count, plan.Annotations.Count);
                new System.Windows.Interop.WindowInteropHelper(dialog) { Owner = data.Application.MainWindowHandle };
                if (dialog.ShowDialog() != true) return Result.Cancelled;

                RelocationEngine.Execute(doc, plan, delta, report);
                ShowResult(report);
                return report.KeptChanges ? Result.Succeeded : Result.Cancelled;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                report.AddIssue(null, "Команда переноса", ex.Message);
                ShowResult(report);
                return report.KeptChanges ? Result.Succeeded : Result.Cancelled;
            }
        }
        private static void ShowResult(RelocationReport report)
        {
            string path = report.TrySave();
            var dialog = new TaskDialog("ARV — результат переноса")
            {
                MainInstruction = report.KeptChanges ? (report.Issues.Count == 0 ? "Перенос выполнен" : "Перенос сохранён с замечаниями") : "Нет сохранённых изменений",
                MainContent = "Сохранено этапов: " + report.CommittedStages.Count + ". Ошибок/замечаний: " + report.Issues.Count +
                    ". Удалено некорректных размеров: " + report.DeletedInvalidDimensions.Count + ".\n\n" +
                    string.Join("\n\n", report.Issues.Take(6)) + (report.Issues.Count > 6 ? "\n\nПолный список — в подробностях и отчёте." : "") + "\n\nОтчёт: " + path,
                ExpandedContent = report.IssueList(),
                CommonButtons = TaskDialogCommonButtons.Close
            };
            dialog.Show();
        }
    }

#endif
    internal sealed partial class RelocationReport
    {
        public readonly System.Collections.Generic.HashSet<ArvId> InvalidDimensionDeletionRequests = new System.Collections.Generic.HashSet<ArvId>();
        public readonly System.Collections.Generic.HashSet<ArvId> DeletedInvalidDimensions = new System.Collections.Generic.HashSet<ArvId>();
        public readonly System.Collections.Generic.List<string> Lines = new System.Collections.Generic.List<string>();
        public RelocationReport(string title)
        {
            Lines.Add("ARV Origin Relocator " + typeof(RelocationReport).Assembly.GetName().Version + " / Revit " + RevitSupport.TargetYear);
            Lines.Add("UTC: " + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            Lines.Add("Документ: " + title);
        }
        public string Save()
        {
            // Prefer the package folder; fall back to LocalAppData when installed in a read-only folder.
            string folder = Path.Combine(Path.GetDirectoryName(typeof(RelocationReport).Assembly.Location), "reports");
            try { return Write(folder); }
            catch (IOException) { return Write(FallbackFolder()); }
            catch (UnauthorizedAccessException) { return Write(FallbackFolder()); }
        }
        private static string FallbackFolder()
        { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ARV", "OriginRelocator", "reports"); }
        private string Write(string folder)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "relocation-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") +
                "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
            File.WriteAllLines(path, Lines.Concat(new[] { "", "ИТОГОВЫЙ СПИСОК ОШИБОК И ЗАМЕЧАНИЙ (" + Issues.Count + ")", IssueList() }), new UTF8Encoding(true));
            return path;
        }
        public string TrySave() { try { return Save(); } catch (Exception e) { return "Не удалось записать отчёт: " + e.Message; } }
        public static string Describe(Element e)
        { return e == null ? "(элемент отсутствует)" : e.Id.GetIdValue() + " / " + e.GetType().Name + " / " + e.Name; }
    }
}
