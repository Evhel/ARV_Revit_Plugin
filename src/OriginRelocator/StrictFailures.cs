using ARV.Common;
#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace Arv.OriginRelocator
{
    internal sealed class StrictFailures : IFailuresPreprocessor
    {
        private readonly RelocationReport report;
        private readonly RelocationPlan plan;
        private readonly HashSet<ArvId> attempted = new HashSet<ArvId>();
        public StrictFailures(RelocationReport report, RelocationPlan plan) { this.report = report; this.plan = plan; }
        public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
        {
            var failures = accessor.GetFailureMessages();
            var invalid = new List<FailureMessageAccessor>();
            bool otherError = false;
            foreach (var failure in failures)
            {
                report.Lines.Add("Revit / " + failure.GetSeverity() + ": " + failure.GetDescriptionText() +
                    " / ID: " + string.Join(", ", failure.GetFailingElementIds().Select(x => x.GetIdValue())));
                if (failure.GetSeverity() == FailureSeverity.Warning) continue;
                var failing = failure.GetFailingElementIds();
                if (failing.Count == 0) report.AddIssue(null, report.CurrentStage ?? "Revit", failure.GetDescriptionText());
                else foreach (var id in failing) report.AddIssue(id, report.CurrentStage ?? "Revit", failure.GetDescriptionText());
                if (failure.GetSeverity() == FailureSeverity.Error &&
                    failure.GetFailureDefinitionId().Equals(BuiltInFailures.DimensionFailures.DimensionReferencesInvalid)) invalid.Add(failure);
                else otherError = true;
            }
            // Resolve only the explicitly authorized error. Revit can reject this transaction; already committed stages are retained.
            if (otherError) return FailureProcessingResult.ProceedWithRollBack;
            if (invalid.Count == 0) return FailureProcessingResult.Continue;
            var ids = invalid.SelectMany(f => f.GetFailingElementIds()).GroupBy(id => id.GetIdValue()).Select(g => g.First()).ToList();
            var doc = accessor.GetDocument();
            if (ids.Count == 0 || ids.Any(id => attempted.Contains(id.GetIdValue()) ||
                !plan.OriginalIds.Contains(id.GetIdValue()) || !(doc.GetElement(id) is Dimension)))
            {
                report.Lines.Add("Удаление размеров не выполнено: ошибка повторилась либо её ID не являются размерами исходного набора.");
                return FailureProcessingResult.ProceedWithRollBack;
            }
            try
            {
                string reason;
                if (!accessor.IsElementsDeletionPermitted(ids, out reason))
                {
                    report.Lines.Add("Revit запретил удаление некорректных размеров: " + reason);
                    return FailureProcessingResult.ProceedWithRollBack;
                }
                attempted.UnionWith(ids.Select(id => id.GetIdValue()));
                accessor.DeleteElements(ids);
                report.InvalidDimensionDeletionRequests.UnionWith(ids.Select(id => id.GetIdValue()));
                report.Lines.Add("ЗАПРОШЕНО УДАЛЕНИЕ РАЗМЕРОВ С НЕКОРРЕКТНЫМИ ОПОРАМИ: " + string.Join(", ", ids.Select(id => id.GetIdValue())));
                // Regenerate failures and let Revit verify that deletion resolved the error.
                return FailureProcessingResult.ProceedWithCommit;
            }
            catch (Exception ex)
            {
                report.Lines.Add("Не удалось удалить некорректные размеры: " + ex.Message);
                return FailureProcessingResult.ProceedWithRollBack;
            }
        }
    }
    internal static class InvalidDimensionRecovery
    {
        internal static void AcceptCommittedDeletions(Document doc, RelocationPlan plan, RelocationReport report)
        {
            // Called only after the stage committed. Do not exempt arbitrary missing elements from validation.
            foreach (ArvId id in report.InvalidDimensionDeletionRequests.Where(id =>
                !report.DeletedInvalidDimensions.Contains(id) && doc.GetElement(ARV.Common.ElementIds.Create(id)) == null).ToList())
            {
                report.DeletedInvalidDimensions.Add(id);
                plan.Models.RemoveAll(s => s.Id.GetIdValue() == id);
                plan.ModelRoots.RemoveAll(s => s.GetIdValue() == id);
                plan.Annotations.RemoveAll(s => s.Id.GetIdValue() == id);
                plan.Stationary.RemoveAll(s => s.Id.GetIdValue() == id);
                plan.SheetStates.RemoveAll(s => s.Id.GetIdValue() == id);
                plan.ViewGraphics.RemoveAll(g => g.State.Id.GetIdValue() == id);
                plan.Pins.Remove(id);
                string description;
                if (!plan.OriginalDescriptions.TryGetValue(id, out description)) description = id.ToString();
                report.Lines.Add("УДАЛЁН НЕКОРРЕКТНЫЙ РАЗМЕР (этап подтверждён): " + description);
            }
        }
    }
}
