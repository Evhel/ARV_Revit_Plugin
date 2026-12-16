using System;
using Autodesk.Revit.DB;
namespace ARV.Productivity
{
    internal sealed class BrushDuplicateMarkWarnings:IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
        {
            foreach(var failure in accessor.GetFailureMessages())
            {
                string text=failure.GetDescriptionText();
                bool mark=text.IndexOf("«Марка»",StringComparison.OrdinalIgnoreCase)>=0||text.IndexOf("\"Марка\"",StringComparison.OrdinalIgnoreCase)>=0||text.IndexOf("\"Mark\"",StringComparison.OrdinalIgnoreCase)>=0||text.IndexOf("“Mark”",StringComparison.OrdinalIgnoreCase)>=0;
                if(mark&&failure.GetSeverity()==FailureSeverity.Warning&&failure.GetFailureDefinitionId()==BuiltInFailures.GeneralFailures.DuplicateValue)accessor.DeleteWarning(failure);
            }
            return FailureProcessingResult.Continue;
        }
    }
}
