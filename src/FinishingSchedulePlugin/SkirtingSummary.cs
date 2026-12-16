using System;
using System.Collections.Generic;
using System.Linq;
namespace FinishingSchedulePlugin
{
    public sealed class SkirtingItem
    {public string Description {get;set;} public double Length {get;set;}}
    public sealed class SkirtingSummary
    {
        public double Length {get;private set;}
        public string Description {get;private set;}
        public static SkirtingSummary Calculate(IEnumerable<SkirtingItem> items,double reservePercent)
        {
            if(double.IsNaN(reservePercent)||double.IsInfinity(reservePercent)||reservePercent<0||reservePercent>100)throw new ArgumentException("Коэффициент должен быть от 0 до 100.");
            var rows=items.ToList();
            if(rows.Any(i=>i==null||string.IsNullOrWhiteSpace(i.Description)||double.IsNaN(i.Length)||double.IsInfinity(i.Length)||i.Length<0))throw new ArgumentException("Плинтус должен иметь описание и корректную длину.");
            return new SkirtingSummary{Length=rows.Sum(i=>i.Length)*(1+reservePercent/100),Description=string.Join("; ",rows.Select(i=>i.Description).Distinct(StringComparer.Ordinal).OrderBy(s=>s,StringComparer.CurrentCultureIgnoreCase))};
        }
    }
}
