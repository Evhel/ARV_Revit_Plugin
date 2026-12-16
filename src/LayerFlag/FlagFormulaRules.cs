using System.Text.RegularExpressions;
namespace ARV.LayerFlag
{
    internal static class FlagFormulaRules
    {
        public const string Selector = "Положение для выбора стороны";
        public static string SelectorFormula(string position) => "if(" + position + " = 90, 91, " + position + ")";
        public static string Repair(string formula, string position)
        {
            if (string.IsNullOrWhiteSpace(formula)) return formula;
            string parameter = @"(?<![\p{L}\p{N}_])" + Regex.Escape(position) + @"(?![\p{L}\p{N}_])";
            var options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
            // Меняется выбор ветви на границе 90. В выражениях угла исходное
            // значение остаётся 90: подмена всей переменной дала бы наклон 1°.
            var pieces = Regex.Split(formula, "(\"[^\"]*\")");
            for (int i=0; i<pieces.Length; i+=2)
            {
                string result = Regex.Replace(pieces[i], parameter + @"(?=\s*[<>=])", Selector, options);
                pieces[i] = Regex.Replace(result, @"(?<relation>[<>=]\s*)" + parameter, m => m.Groups["relation"].Value + Selector, options);
            }
            return string.Concat(pieces);
        }
    }
}
