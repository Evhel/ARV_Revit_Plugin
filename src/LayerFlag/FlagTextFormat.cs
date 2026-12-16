using System;
namespace ARV.LayerFlag
{
    public static class FlagTextFormat
    {
        public const string NormalFamily = "ARV_Флажок";
        public const string CompactFamily = "ARV_Флажок_0.85";
        public const string LegacyFamily = "ARV_Флажок_2";
        public static string FamilyName(bool compact) => compact ? CompactFamily : NormalFamily;
        public static double Factor(bool compact) => compact ? 0.85 : 1.0;
        public static bool TryGetCompact(string familyName, out bool compact)
        {
            compact = familyName == CompactFamily;
            return compact || familyName == NormalFamily || familyName == LegacyFamily;
        }
        public static double NormalWidthScale(double actual, bool compact)
        {
            if (double.IsNaN(actual) || double.IsInfinity(actual) || actual <= 0)
                throw new InvalidOperationException("Некорректный коэффициент ширины шрифта семейства.");
            if (compact && Math.Abs(actual - 0.85) > 1e-6)
                throw new InvalidOperationException("В семействе ARV_Флажок_0.85 задайте коэффициент ширины 0,85 всем меткам названия и толщины. Плагин не изменяет шрифты семейства.");
            return actual / Factor(compact);
        }
        public static double Width(double normalTextWidthMm, bool compact)
        {
            if (double.IsNaN(normalTextWidthMm) || double.IsInfinity(normalTextWidthMm) || normalTextWidthMm < 0)
                throw new InvalidOperationException("Не удалось измерить ширину подписи флажка.");
            // Масштабируется вся прежняя ширина, включая минимум и отступы.
            return Math.Max(15, normalTextWidthMm + 3) * Factor(compact);
        }
    }
}
