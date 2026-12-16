using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using Autodesk.Revit.Attributes;
using System.Windows.Interop;
using ARV.Common;
namespace ARV.LayerFlag
{
    [Transaction(TransactionMode.Manual)]
    public sealed class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument ui; Document doc;
                if (!RevitSupport.TryProject(data, out ui, out doc)) return Result.Cancelled;
                FlagFamily.EnsureLoaded(doc);
                var settings = SettingsStore.Read(doc);
                var dialog = new SettingsWindow(MaterialCatalog.Parameters(doc), MaterialCatalog.Materials(doc, settings), settings);
                new WindowInteropHelper(dialog) { Owner = data.Application.MainWindowHandle };
                if (dialog.ShowDialog() != true) return Result.Cancelled;
                using (var tx = new Transaction(doc, "ARV — Настройки флажка"))
                { tx.Start(); SettingsStore.Write(doc, dialog.Settings); RevitSupport.Commit(tx); }
                return Result.Succeeded;
            }
            catch (Exception ex) { message = ex.Message; return Result.Failed; }
        }
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class PlaceCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument ui; Document doc;
                if (!RevitSupport.TryProject(data, out ui, out doc)) return Result.Cancelled;
                var view = doc.ActiveView;
                if (view.IsTemplate || (view.ViewType != ViewType.Section && view.ViewType != ViewType.Elevation && view.ViewType != ViewType.Detail))
                { TaskDialog.Show("ARV — Флажок", "Откройте разрез, фасад или узел с элементами модели."); return Result.Cancelled; }
                var settings = SettingsStore.Read(doc);
                FlagFamily.EnsureLoaded(doc);
                var prepared = FlagFamily.GetLoaded(doc,settings.CompactText);
                var selected = FlagSelection.Pick(ui);
                if (selected.Count == 0) return Result.Cancelled;
                XYZ insertion; FlagPlan plan;
                using (var pickGroup = new TransactionGroup(doc, "ARV — Выбор точки флажка"))
                {
                    pickGroup.Start();
                    using (var tx = new Transaction(doc, "Рабочая плоскость выбора"))
                    {
                        tx.Start(); view.SketchPlane = SketchPlane.Create(doc, Plane.CreateByNormalAndOrigin(view.ViewDirection, view.Origin));
                        RevitSupport.Commit(tx);
                    }
                    insertion = ui.Selection.PickPoint(ObjectSnapTypes.None, selected[0].Element is Wall
                        ? "Укажите место флажка слева или справа от выбранных стен"
                        : "Укажите место флажка сверху или снизу выбранной конструкции");
                    plan = FlagPlanner.Create(doc, view, selected, insertion, settings);
                    if (pickGroup.RollBack() != TransactionStatus.RolledBack) throw new InvalidOperationException("Не удалось восстановить рабочую плоскость вида.");
                }
                using (var group = new TransactionGroup(doc, "ARV — Флажок по слоям"))
                {
                    group.Start();
                    using (var tx = new Transaction(doc, "ARV — Размещение флажка"))
                    {
                        tx.Start();
                        if (!prepared.Symbol.IsActive) { prepared.Symbol.Activate(); doc.Regenerate(); }
                        var flag = doc.Create.NewFamilyInstance(insertion, prepared.Symbol, view);
                        FlagLayout.Fill(doc, view, flag, prepared, plan.Rows, insertion);
                        FlagLayout.Orient(doc, view, flag, insertion, plan);
                        doc.Regenerate(); FlagBindings.Write(flag,selected,insertion);
                        RevitSupport.Commit(tx);
                    }
                    if (group.Assimilate() != TransactionStatus.Committed) throw new InvalidOperationException("Revit не подтвердил создание флажка.");
                }
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex) { message = ex.Message; return Result.Failed; }
        }
    }
}
