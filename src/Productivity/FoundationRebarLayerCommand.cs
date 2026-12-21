extern alias ConcreteLayer;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;
using RebarLayerFamily = ConcreteLayer::ARV.RoofLayerHost.RebarLayerFamily;

namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed class FoundationRebarLayerCommand : ToolCommand
    {
        private const string Caption = "Слой под ФП";

        protected override Result Run()
        {
            var sources = Selected(WaterproofingUnion.CanSelect,
                "Выберите объёмный элемент, готовый слой или несколько элементов, затем нажмите «Готово».");
            if (sources.Count == 0) return Result.Cancelled;

            var materials = Types<Material>(Doc);
            if (materials.Count == 0)
            {
                Report(Caption, "В проекте нет материалов для нового слоя.");
                return Result.Cancelled;
            }
            var options = new ToolWindow(Caption, "Слой строится под выбранными элементами. Толщина измеряется перпендикулярно каждой нижней грани.");
            options.Note(sources.Count == 1 ? "Основа: " + sources[0].Name + " (ID " + sources[0].Id + ")" :
                "Выбрано элементов: " + sources.Count);
            options.RunButton.Content = "Создать слой";
            var thicknessInput = options.Text("Толщина по нормали, мм", "100");
            var materialInput = options.Choice("Материал", materials);
            materialInput.SelectedIndex = -1;
            double thickness = 0;
            Material material = null;
            options.Validate = () =>
            {
                double minimum = App.Application.ShortCurveTolerance * 304.8;
                thickness = ToolWindow.Number(thicknessInput, "Толщина", minimum);
                material = (Material)Doc.GetElement(ElementIds.Create(ToolWindow.Id(materialInput)));
            };
            if (!options.Show(Owner)) return Result.Cancelled;

            var tag = "ARV_FoundationLayer|normal-mm=" + thickness.ToString("R", CultureInfo.InvariantCulture) +
                "|material=" + material.UniqueId + "|sources=" +
                string.Join(";", sources.Select(element => element.UniqueId).Distinct().OrderBy(id => id, StringComparer.Ordinal));
            const string viewName = "под ФП";
            var existing = new FilteredElementCollector(Doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                .FirstOrDefault(instance => instance.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() == tag);
            if (existing != null)
            {
                TaskDialog.Show(Caption, "Для этого выбора, толщины и материала слой уже существует.\n\n" +
                    RebarLayerFamily.Show(Ui, existing, viewName));
                return Result.Succeeded;
            }

            string template = RebarLayerFamily.FindTemplate(App);
            if (template == null) return Result.Cancelled;
            var bodies = new List<Solid>();
            string folder = Path.Combine(Path.GetTempPath(), "ARV-FoundationLayer-" + Guid.NewGuid().ToString("N"));
            string stage = "Чтение геометрии выбранных элементов";
            Document familyDoc = null;
            try
            {
                XYZ anchor;
                double shortEdge = App.Application.ShortCurveTolerance;
                var previous = sources.Count == 1 ? sources[0] as FamilyInstance : null;
                if (previous != null) stage = "Построение по нижним граням семейства " + previous.Id;
                if (previous != null && FoundationLayerGeometry.TryBuildBelowLayer(previous, Feet(thickness), shortEdge, bodies))
                    anchor = previous.GetTransform().Origin;
                else using (var foundation = WaterproofingUnion.Build(sources, Warnings))
                {
                    anchor = foundation.Origin;
                    if (Warnings.Count != 0) throw new InvalidOperationException(string.Join("\n", Warnings));
                    stage = "Построение нижней оболочки";
                    string endReport;
                    using (var shell = WaterproofingLowerShell.Build(foundation.Body, App.Application.ShortCurveTolerance, out endReport, alignEnds: false))
                    {
                        stage = "Создание объёмного слоя под нижними гранями";
                        FoundationLayerGeometry.Build(shell, Feet(thickness), App.Application.ShortCurveTolerance, bodies);
                    }
                }
                var level = new FilteredElementCollector(Doc).OfClass(typeof(Level)).Cast<Level>()
                    .OrderBy(item => Math.Abs(item.ProjectElevation - anchor.Z)).FirstOrDefault();
                if (level == null) throw new InvalidOperationException("В проекте нет уровня для размещения слоя.");
                stage = "Создание семейства основы арматуры";
                familyDoc = App.Application.NewFamilyDocument(template);
                RebarLayerFamily.Build(Doc, familyDoc, material, bodies, note => stage = note, nativeBlend: true);
                Directory.CreateDirectory(folder);
                familyDoc.SaveAs(Path.Combine(folder, "ARV_СлойПодФП_" + Guid.NewGuid().ToString("N") + ".rfa"), new SaveAsOptions());
                stage = "Загрузка основы арматуры";
                var id = RebarLayerFamily.Load(Doc, familyDoc, level, anchor, tag, bodies, note => stage = note);
                string display = RebarLayerFamily.Show(Ui, (FamilyInstance)Doc.GetElement(id), viewName);
                TaskDialog.Show(Caption, "Создан слой " + thickness.ToString("0.###") + " мм по нормали. Материал: " +
                    material.Name + ". Revit подтвердил, что слой подходит как основа арматуры.\n\n" + display +
                    "\n\nДля следующего слоя выберите созданный элемент и повторите команду. При изменении основы слои автоматически не обновляются.");
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Report(Caption, stage + ". " + ex.Message);
                return Result.Cancelled;
            }
            finally
            {
                try { familyDoc?.Close(false); }
                finally
                {
                    foreach (var body in bodies) body.Dispose();
                    try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
