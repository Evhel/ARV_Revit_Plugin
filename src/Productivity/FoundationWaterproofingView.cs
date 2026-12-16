using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using ARV.Common;

namespace ARV.Productivity
{
    internal static class WaterproofingView
    {
        internal static string Prepare(Document document, IList<string> warnings)
        {
            var view = document.ActiveView;
            if (!view.CanUseTemporaryVisibilityModes())
                throw new InvalidOperationException("Этот вид не поддерживает временную изоляцию.");
            using (var transaction = new Transaction(document, "ARV — временно изолировать формы и крыши"))
            {
                transaction.Start();
                // Replace the previous hide/isolate set; do not alter any persistent category
                // settings, templates, temporary view properties or other temporary view modes.
                if (view.IsTemporaryHideIsolateActive())
                    view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                view.IsolateCategoriesTemporary(new[] {
                    ElementIds.Create(BuiltInCategory.OST_Mass),
                    ElementIds.Create(BuiltInCategory.OST_Roofs)
                });
                if (!view.IsTemporaryHideIsolateActive())
                    throw new InvalidOperationException("Revit не включил временную изоляцию.");
                RevitSupport.Commit(transaction);
            }
            bool massShown = false;
            try
            {
                document.MassDisplayTemporaryOverride = MassDisplayTemporaryOverrideType.ShowMassFormAndFloors;
                massShown = document.MassDisplayTemporaryOverride == MassDisplayTemporaryOverrideType.ShowMassFormAndFloors;
                if (!massShown) warnings.Add("Revit не включил показ форм.");
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (Exception ex) { warnings.Add("Не удалось включить показ форм: " + ex.Message); }
            return "На текущем виде временно изолированы «Формы» и «Крыши». " +
                "Для возврата вида сбросьте временное скрытие/изоляцию (значок очков)." +
                (massShown ? "" : " Включите показ форм вручную.");
        }
    }
}
