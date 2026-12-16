#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;

namespace ARV.Productivity
{
    public sealed class TemplateBatchAvailability : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication application, CategorySet categories) { return true; }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ModelsToTemplatesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var window = new ModelsToTemplatesWindow();
            new WindowInteropHelper(window) { Owner = data.Application.MainWindowHandle };
            List<ReportRow> rows = null;
            int succeeded = 0;
            window.RunBatch = (settings, progress) =>
            {
                var paths = settings.Validate();
                rows = new List<ReportRow>();
                for (int i = 0; i < settings.Items.Count; i++)
                {
                    var item = settings.Items[i];
                    string prefix = "Файл " + (i + 1) + " из " + settings.Items.Count + ": " + item.SourceName + " — ";
                    var notices = new List<string>();
                    try
                    {
                        string summary = TemplateModelConverter.Convert(data.Application.Application, item.SourcePath, paths[i], stage => progress(prefix + stage), notices);
                        succeeded++;
                        rows.Add(new ReportRow { Group = "Создано", Element = item.SourceName, Detail = paths[i] + "\n" + summary });
                    }
                    catch (Exception ex)
                    {
                        rows.Add(new ReportRow { Group = "Ошибка", Element = item.SourceName, Detail = ex.Message });
                    }
                    foreach (string notice in notices.Distinct())
                        rows.Add(new ReportRow { Group = "Замечания", Element = item.SourceName, Detail = notice });
                }
            };
            if (window.ShowDialog() != true) return Result.Cancelled;
            var report = ReportUi.Create("Перевести модели в шаблоны", "Создано: " + succeeded + "; ошибок: " + (window.ItemCount - succeeded) + ". Исходные RVT не изменялись.", rows);
            new WindowInteropHelper(report) { Owner = data.Application.MainWindowHandle };
            report.ShowDialog();
            return Result.Succeeded;
        }
    }

    internal static class TemplateModelConverter
    {
        public static string Convert(Autodesk.Revit.ApplicationServices.Application app, string source, string destination, Action<string> progress, List<string> notices)
        {
            // Revit and transmission metadata are allowed to touch ONLY these new copies.
            string work = Path.Combine(Path.GetTempPath(), "ARV-Templates-" + Guid.NewGuid().ToString("N"));
            string staging = Path.Combine(Path.GetDirectoryName(destination), ".ARV-Templates-" + Guid.NewGuid().ToString("N"));
            Document doc = null;
            bool canClean = true;
            try
            {
                progress("копирование RVT");
                Directory.CreateDirectory(work);
                Directory.CreateDirectory(staging);
                string copy = Path.Combine(work, "source.rvt");
                File.Copy(source, copy, false);
                File.SetAttributes(copy, FileAttributes.Normal);
                DisableLinkLoading(copy);
                progress("открытие без рабочих наборов");
                using (var info = BasicFileInfo.Extract(copy))
                using (var options = new OpenOptions())
                using (var modelPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(copy))
                {
                    if (info.IsSavedInLaterVersion) throw new InvalidOperationException("Модель сохранена в более новой версии Revit.");
                    if (info.IsWorkshared) options.DetachFromCentralOption = DetachFromCentralOption.DetachAndDiscardWorksets;
                    doc = app.OpenDocumentFile(modelPath, options);
                }
                if (doc.IsFamilyDocument || doc.IsReadOnly) throw new InvalidOperationException("Нужен проект Revit, доступный для обработки.");
                if (doc.IsWorkshared) throw new InvalidOperationException("Revit не отключил совместную работу. Шаблон не сохранён.");
                progress("удаление обобщённых моделей и связей");
                var generic = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_GenericModel).WhereElementIsNotElementType().ToElementIds();
                var links = LinkIds(doc);
                int genericCount = generic.Count;
                int linkCount = links.Count;
                var failures = new TemplateConversionFailures(notices);
                using (var transaction = new Transaction(doc, "ARV — Подготовить шаблон"))
                {
                    transaction.Start();
                    transaction.SetFailureHandlingOptions(transaction.GetFailureHandlingOptions().SetFailuresPreprocessor(failures).SetClearAfterRollback(true).SetForcedModalHandling(true));
                    var ids = new HashSet<ArvId>(generic.Concat(links).Select(id => id.GetIdValue()));
                    // Deleting a link type also deletes its instances, including pinned ones.
                    foreach (var element in new FilteredElementCollector(doc).WhereElementIsNotElementType())
                        if ((ids.Contains(element.Id.GetIdValue()) || ids.Contains(element.GetTypeId().GetIdValue())) && element.Pinned) element.Pinned = false;
                    if (ids.Count > 0) doc.Delete(ids.Select(id => ARV.Common.ElementIds.Create(id)).ToList());
                    RevitSupport.Commit(transaction);
                }
                if (new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_GenericModel).WhereElementIsNotElementType().Any() || LinkIds(doc).Count > 0)
                    throw new InvalidOperationException("В модели остались обобщённые модели или связи. Шаблон не сохранён.");
                progress("сохранение .rte");
                string result = Path.Combine(staging, "template.rte");
                using (var save = new SaveAsOptions { OverwriteExistingFile = false, Compact = true, MaximumBackups = 1 })
                    doc.SaveAs(result, save);
                // Never replace an existing template until SaveAs AND Close have succeeded.
                if (!doc.Close(false)) throw new InvalidOperationException("Не удалось закрыть временный шаблон.");
                doc = null;
                if (!File.Exists(result) || new FileInfo(result).Length == 0) throw new IOException("Revit не создал файл шаблона.");
                progress("запись в выбранную папку");
                if (File.Exists(destination)) File.Replace(result, destination, null);
                else File.Move(result, destination);
                return "Удалено экземпляров «Обобщённые модели»: " + genericCount + "; определений связей: " + linkCount + ". Совместная работа отключена.";
            }
            finally
            {
                if (doc != null && doc.IsValidObject)
                {
                    try { canClean = doc.Close(false); }
                    catch (Exception ex) { canClean = false; notices.Add("Не удалось закрыть временный документ: " + ex.Message); }
                }
                if (canClean) { Clean(work, notices); Clean(staging, notices); }
                else notices.Add("Временный документ остался открыт. Его копии сохранены в: " + work + "; " + staging);
            }
        }

        private static void DisableLinkLoading(string copy)
        {
            using (var path = ModelPathUtils.ConvertUserVisiblePathToModelPath(copy))
            using (var data = TransmissionData.ReadTransmissionData(path))
            {
                if (data == null) return;
                bool changed = false;
                foreach (var id in data.GetAllExternalFileReferenceIds())
                {
                    var reference = data.GetLastSavedReferenceData(id);
                    if (reference.ExternalFileReferenceType != ExternalFileReferenceType.RevitLink && reference.ExternalFileReferenceType != ExternalFileReferenceType.CADLink) continue;
                    data.SetDesiredReferenceData(id, reference.GetPath(), reference.PathType, false);
                    changed = true;
                }
                if (changed) { data.IsTransmitted = true; TransmissionData.WriteTransmissionData(path, data); }
            }
        }

        private static ICollection<ElementId> LinkIds(Document doc)
        {
            var ids = new HashSet<ArvId>();
            foreach (var id in ExternalFileUtils.GetAllExternalFileReferences(doc))
            {
                var reference = ExternalFileUtils.GetExternalFileReference(doc, id);
                if (reference.ExternalFileReferenceType == ExternalFileReferenceType.RevitLink || reference.ExternalFileReferenceType == ExternalFileReferenceType.CADLink || reference.ExternalFileReferenceType == ExternalFileReferenceType.DWFMarkup)
                    ids.Add(id.GetIdValue());
            }
            foreach (var element in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkType))) ids.Add(element.Id.GetIdValue());
            foreach (var element in new FilteredElementCollector(doc).OfClass(typeof(PointCloudType))) ids.Add(element.Id.GetIdValue());
            foreach (ImageType image in new FilteredElementCollector(doc).OfClass(typeof(ImageType)))
                if (image.Source == ImageTypeSource.Link) ids.Add(image.Id.GetIdValue());
            return ids.Select(id => ARV.Common.ElementIds.Create(id)).ToList();
        }

        private static void Clean(string path, List<string> notices)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (Exception ex) { notices.Add("Не удалось удалить временную папку «" + path + "»: " + ex.Message); }
        }
    }

    internal sealed class TemplateConversionFailures : IFailuresPreprocessor
    {
        private readonly List<string> notices;
        public TemplateConversionFailures(List<string> notices) { this.notices = notices; }
        public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
        {
            bool error = false;
            foreach (var failure in accessor.GetFailureMessages())
            {
                notices.Add(failure.GetDescriptionText());
                if (failure.GetSeverity() == FailureSeverity.Warning) accessor.DeleteWarning(failure);
                else error = true;
            }
            return error ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }
    }
}
