#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace ARV.LayerFlag
{
    public sealed class LayerRow
    {
        public string MaterialKey { get; set; }
        public string Name { get; set; }
        public double ThicknessMm { get; set; }
        public string Source { get; set; }
        public double? MaximumThicknessMm { get; set; }
        public bool NominalVariableThickness { get; set; }
        public string ThicknessText
        {
            get
            {
                var culture = CultureInfo.GetCultureInfo("ru-RU");
                string minimum = ThicknessMm.ToString("0.###", culture);
                string maximum = (MaximumThicknessMm ?? ThicknessMm).ToString("0.###", culture);
                if (NominalVariableThickness) return "от " + minimum + " мм (перем.)";
                if (minimum != maximum) return minimum + "–" + maximum + " мм";
                return minimum == "0" ? "" : minimum + " мм";
            }
        }
        // Непечатный символ сохраняет строку метки Revit и не даёт пустому параметру стать знаком вопроса.
        public string ThicknessCellText => ThicknessText.Length == 0 ? "\u200B" : ThicknessText;
    }
    public sealed class HostSlice
    {
        public ArvId ElementId;
        public string SourceKey;
        public double Start, End;
        public bool Reverse;
        public readonly List<LayerRow> Layers = new List<LayerRow>();
    }
    public struct SliceInterval
    {
        public double Start, End;
        public SliceInterval(double start, double end) { Start = Math.Min(start, end); End = Math.Max(start, end); }
    }
    public static class LayerOrder
    {
        public static List<SliceInterval> Merge(IEnumerable<SliceInterval> intervals, double tolerance)
        {
            var result = new List<SliceInterval>();
            foreach (var next in intervals.OrderBy(i => i.Start))
            {
                if (next.End - next.Start <= tolerance) continue;
                if (result.Count == 0 || next.Start > result[result.Count - 1].End + tolerance) result.Add(next);
                else
                {
                    var last = result[result.Count - 1]; last.End = Math.Max(last.End, next.End);
                    result[result.Count - 1] = last;
                }
            }
            return result;
        }
        public static List<LayerRow> Build(IEnumerable<HostSlice> slices, ISet<string> excluded, double tolerance, bool allowSpatialOverlap = false)
        {
            var ordered = slices.OrderBy(s => s.Start).ThenBy(s => s.ElementId).ThenBy(s => s.SourceKey, StringComparer.Ordinal).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var slice = ordered[i];
                if (slice.End <= slice.Start || slice.Layers.Count == 0)
                    throw new InvalidOperationException("Не удалось определить полный состав элемента " + slice.ElementId + ".");
                if (!allowSpatialOverlap && i > 0 && slice.Start < ordered[i - 1].End - tolerance)
                    throw new InvalidOperationException("Элементы " + ordered[i - 1].ElementId + " и " + slice.ElementId + " перекрываются в выбранном сечении. Укажите другое место флажка.");
            }
            var result = new List<LayerRow>();
            foreach (var slice in ordered)
            {
                IEnumerable<LayerRow> rows = slice.Reverse ? slice.Layers.AsEnumerable().Reverse() : slice.Layers;
                // Повторяющийся материал в разных физических слоях не является дубликатом.
                result.AddRange(rows.Where(r => !excluded.Contains(r.MaterialKey)));
            }
            return result;
        }
        public static List<HostSlice> FromPlacement(IList<HostSlice> slices, double position, double tolerance, out bool fromPositive, out double nearest)
        {
            if (slices.Count == 0) throw new InvalidOperationException("Не выбраны элементы для флажка.");
            double min = slices.Min(s => s.Start), max = slices.Max(s => s.End);
            if (position < min - tolerance) { fromPositive = false; nearest = min; }
            else if (position > max + tolerance) { fromPositive = true; nearest = max; }
            else throw new InvalidOperationException("Укажите точку вставки снаружи всей конструкции: слева/справа для стен, сверху/снизу для перекрытий, потолков и кровель.");
            var result = new List<HostSlice>();
            foreach (var source in slices)
            {
                var target = new HostSlice { ElementId = source.ElementId, SourceKey = source.SourceKey, Start = fromPositive ? -source.End : source.Start, End = fromPositive ? -source.Start : source.End, Reverse = fromPositive ? !source.Reverse : source.Reverse };
                target.Layers.AddRange(source.Layers); result.Add(target);
            }
            return result;
        }
        public static string SingleLine(string text)
        {
            return string.Join(" ", (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
