using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using ARV.Common;

namespace ARV.Productivity
{
    // RoofByFace has no public creation API in 2022/2024. The mass is committed first;
    // Revit's native command runs only after this external command returns.
    [Transaction(TransactionMode.Manual)]
    public sealed class FoundationWaterproofingCommand : ToolCommand
    {
        protected override Result Run()
        {
            if (!(Doc.ActiveView is View3D) || Doc.ActiveView.IsTemplate)
            {
                Report("Гидроизоляция ФП", "Откройте 3D-вид, на котором доступны нижние грани плиты.");
                return Result.Cancelled;
            }
            var selected = Ui.Selection.PickObjects(ObjectType.Element,
                new ElementFilter(WaterproofingUnion.CanSelect),
                "Как в Dynamo: выберите плиту и элементы приямков ЦЕЛИКОМ, затем «Готово».")
                .Select(r => Doc.GetElement(r.ElementId)).GroupBy(e => e.Id).Select(g => g.First()).ToList();
            if (selected.Count == 0) return Result.Cancelled;
            WaterproofingUnion geometry = null;
            Solid support = null; string endReport;
            string stage = "Получение и объединение исходных тел";
            try
            {
                geometry = WaterproofingUnion.Build(selected, Warnings);
                stage = "Построение нижней оболочки";
                support = WaterproofingLowerShell.Build(geometry.Body, App.Application.ShortCurveTolerance, out endReport);
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException)
            { support?.Dispose(); geometry?.Dispose(); throw; }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            { support?.Dispose(); geometry?.Dispose(); throw; }
            catch (Exception ex)
            {
                try { ShowGeometryFailure(selected, geometry, stage, ex); return Result.Cancelled; }
                finally { support?.Dispose(); geometry?.Dispose(); }
            }
            XYZ anchor = geometry.Origin;
            Document familyDoc = null;
            string folder = Path.Combine(Path.GetTempPath(), "ARV-Waterproofing-" + Guid.NewGuid().ToString("N"));
            ElementId instanceId;
            string familyName = "ARV_Гидроизоляция_Основа_" + Guid.NewGuid().ToString("N");
            try
            {
                stage = "Создание документа семейства формы";
                string template = FindMassTemplate();
                if (template == null) return Result.Cancelled;
                familyDoc = App.Application.NewFamilyDocument(template);
                if (familyDoc.OwnerFamily.FamilyCategory.Id != ElementIds.Create(BuiltInCategory.OST_Mass))
                    throw new InvalidOperationException("Нужен шаблон концептуальной формы (категория «Формы»).");
                using (var transaction = new Transaction(familyDoc, "ARV — грани основы гидроизоляции"))
                {
                    transaction.Start();
                    stage = "Создание геометрии формы в семействе";
                    var form = FreeFormElement.Create(familyDoc, support);
                    familyDoc.Regenerate();
                    stage = "Проверка геометрии формы в семействе";
                    WaterproofingLowerShell.ValidateCreatedElement(form);
                    RevitSupport.Commit(transaction);
                }
                stage = "Сохранение временного семейства формы";
                Directory.CreateDirectory(folder);
                familyDoc.SaveAs(Path.Combine(folder, familyName + ".rfa"), new SaveAsOptions());
                // Loading a family requires the target document to have no open Transaction.
                // The group also rolls back the automatic load transaction if placement fails.
                using (var group = new TransactionGroup(Doc, "ARV — основа гидроизоляции ФП"))
                {
                    group.Start();
                    stage = "Загрузка семейства формы в проект";
                    Family family = familyDoc.LoadFamily(Doc);
                    if (family == null) throw new InvalidOperationException("Не удалось загрузить основу в проект.");
                    using (var transaction = new Transaction(Doc, "ARV — разместить основу гидроизоляции"))
                    {
                        transaction.Start();
                        stage = "Размещение формы в проекте";
                        var symbol = (FamilySymbol)Doc.GetElement(family.GetFamilySymbolIds().First());
                        if (!symbol.IsActive) symbol.Activate();
                        Doc.Regenerate();
                        var instance = Doc.Create.NewFamilyInstance(anchor, symbol, StructuralType.NonStructural);
                        instanceId = instance.Id;
                        var comment = instance.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                        if (comment != null && !comment.IsReadOnly && comment.StorageType == StorageType.String)
                            comment.Set("ARV: объединение исходных тел по схеме Dynamo. Элементы: " +
                                string.Join(", ", selected.Select(e => e.Id.ToString())) + ". " + endReport);
                        RevitSupport.Commit(transaction);
                    }
                    if (group.Assimilate() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit не подтвердил создание основы.");
                }
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                ShowGeometryFailure(selected, geometry, stage, ex);
                return Result.Cancelled;
            }
            finally
            {
                if (familyDoc != null) familyDoc.Close(false);
                support.Dispose();
                geometry.Dispose();
                // Only this invocation's private temporary directory may be removed.
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                catch (IOException ex) { Warnings.Add("Временные файлы: " + folder + ". " + ex.Message); }
                catch (UnauthorizedAccessException ex) { Warnings.Add("Временные файлы: " + folder + ". " + ex.Message); }
            }
            string visibility;
            try { visibility = WaterproofingView.Prepare(Doc, Warnings); }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (Exception ex)
            {
                Warnings.Add("Основа сохранена, но настройки вида не применены: " + ex.Message);
                visibility = "Включите показ форм и временно изолируйте категории «Формы» и «Крыши» вручную.";
            }
            Ui.RefreshActiveView();
            Ui.Selection.SetElementIds(new[] { instanceId });
            var command = RevitCommandId.LookupPostableCommandId(PostableCommand.RoofByFace);
            bool canPost = App.CanPostCommand(command);
            var dialog = new TaskDialog("ARV — Гидроизоляция ФП")
            {
                MainInstruction = "Нижняя оболочка создана. Элементов: " + selected.Count + ". ID формы: " + instanceId + ". Крыша ещё не создана.",
                MainContent = visibility + "\n\n" + endReport + "\n\n" +
                    "В «Крыше по грани» выберите тип гидроизоляции, смещение 0 и расположение выбранных граней «Верх». " +
                    "Выберите нижние грани основы и нажмите «Создать крышу».\n\n" +
                    "Толщина слоёв задаётся типом крыши и измеряется по нормали. Типы не изменены. " +
                    "После создания проверьте на разрезе толщину и положение под плитой. " +
                    "Основу сохраняйте в проекте; при изменении плиты автоматически она не обновляется.",
                CommonButtons = TaskDialogCommonButtons.Close
            };
            if (canPost) dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Открыть «Крышу по грани»");
            else dialog.ExpandedContent = "Штатная команда сейчас недоступна. Основа сохранена; запустите «Крышу по грани» вручную.";
            if (Warnings.Count > 0) dialog.ExpandedContent += "\n" + string.Join("\n", Warnings);
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Сохранить геометрию для проверки приямков");
            var answer = dialog.Show();
            if (answer == TaskDialogResult.CommandLink2)
                SaveDiagnosticGeometry(selected, Doc.GetElement(instanceId));
            if (answer == TaskDialogResult.CommandLink1)
            {
                try { App.PostCommand(command); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
                {
                    Report("Гидроизоляция ФП", "Основа сохранена. Откройте «Крышу по грани» вручную.", new[] { ex.Message });
                }
            }
            return Result.Succeeded;
        }

        private void ShowGeometryFailure(IEnumerable<Element> sources, WaterproofingUnion geometry, string stage, Exception error)
        {
            string failure = "Этап: " + stage + ".\n\n" + error.Message;
            var dialog = new TaskDialog("ARV — Гидроизоляция ФП")
            {
                MainInstruction = "Основа не создана. Исходные элементы не изменены.",
                MainContent = failure,
                CommonButtons = TaskDialogCommonButtons.Close
            };
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Сохранить геометрию ошибки");
            if (dialog.Show() == TaskDialogResult.CommandLink1)
                SaveDiagnosticGeometry(sources, null, geometry?.Body, geometry?.Origin, failure);
        }

        private void SaveDiagnosticGeometry(IEnumerable<Element> sources, Element result, Solid union = null, XYZ origin = null, string failure = null)
        {
            using (var picker = new System.Windows.Forms.SaveFileDialog
            {
                Title = "Сохранить геометрию приямков для проверки",
                Filter = "Геометрия для проверки (*.json)|*.json",
                FileName = failure == null ? "ARV_гидроизоляция_геометрия.json" : "ARV_гидроизоляция_ошибка.json",
                AddExtension = true, OverwritePrompt = true
            })
            {
                if (picker.ShowDialog(new TemplateOwner(Owner)) != System.Windows.Forms.DialogResult.OK) return;
                try
                {
                    WaterproofingDiagnostics.Save(picker.FileName, sources, result, union, origin, failure);
                    Report("Гидроизоляция ФП", "Геометрия сохранена. Передайте этот JSON для проверки.", new[] { picker.FileName });
                }
                catch (Exception ex)
                {
                    Report("Гидроизоляция ФП", result == null ? "Не удалось сохранить геометрию. Основа не создана." : "Не удалось сохранить геометрию. Основа в модели сохранена.", new[] { ex.Message });
                }
            }
        }
        private string FindMassTemplate()
        {
            string common = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Autodesk", "RVT " + RevitSupport.TargetYear, "Family Templates");
            string[] roots = { App.Application.FamilyTemplatePath, common };
            string[] names = { "Metric Mass.rft", "Метрическая система, формообразующий элемент.rft" };
            foreach (string root in roots.Where(p => !string.IsNullOrEmpty(p) && Directory.Exists(p)).Distinct())
            {
                var files = Directory.EnumerateFiles(root, "*.rft", SearchOption.AllDirectories)
                    .Where(p => names.Contains(Path.GetFileName(p), StringComparer.OrdinalIgnoreCase))
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
                if (files.Count > 0) return files[0];
            }
            using (var picker = new System.Windows.Forms.OpenFileDialog
            {
                Title = "Выберите метрический шаблон концептуальной формы Revit " + RevitSupport.TargetYear,
                Filter = "Шаблон семейства Revit (*.rft)|*.rft", CheckFileExists = true
            })
                return picker.ShowDialog(new TemplateOwner(Owner)) == System.Windows.Forms.DialogResult.OK ? picker.FileName : null;
        }

        private sealed class TemplateOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; }
            internal TemplateOwner(IntPtr owner) { Handle = owner; }
        }
    }
}
