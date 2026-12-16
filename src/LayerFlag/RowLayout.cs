using System;
using System.Collections.Generic;
using System.Linq;
namespace ARV.LayerFlag
{
    public sealed class RowMetrics
    {
        public double WidthMm,TextHeightMm;
    }
    public sealed class RowPlacement
    {
        public double LeftMm,TopMm,UnderlineMm,WidthMm,HeightMm;
    }
    public static class RowLayout
    {
        public const double HorizontalPadding=1, VerticalPadding=0.5;
        private static bool Finite(double value)=>!double.IsNaN(value) && !double.IsInfinity(value);
        public static double Width(double naturalTextMm,double maximumMm)
        {
            if(!Finite(naturalTextMm) || naturalTextMm<0 || !Finite(maximumMm) || maximumMm<20 || maximumMm>300)throw new InvalidOperationException("Максимальная ширина строки должна быть от 20 до 300 мм.");
            return Math.Min(maximumMm,Math.Max(15,Math.Ceiling((naturalTextMm+HorizontalPadding*2+0.2)*10)/10));
        }
        public static List<RowPlacement> Arrange(IList<RowMetrics> rows,bool toLeft,bool below)
        {
            if(rows.Count==0 || rows.Any(row=>!Finite(row.WidthMm) || row.WidthMm<=0 || !Finite(row.TextHeightMm) || row.TextHeightMm<=0))throw new InvalidOperationException("Не удалось измерить строки флажка.");
            double width=rows.Max(row=>row.WidthMm);
            var heights=rows.Select(row=>Math.Max(4,row.TextHeightMm+VerticalPadding*2)).ToArray();
            double top=below?0:heights.Sum(); var result=new List<RowPlacement>();
            for(int i=0;i<rows.Count;i++)
            {
                result.Add(new RowPlacement{LeftMm=toLeft?-width:0,TopMm=top,UnderlineMm=top-heights[i],WidthMm=width,HeightMm=heights[i]});
                top-=heights[i];
            }
            return result;
        }
        public static string Text(LayerRow row)=>row.Name+(row.ThicknessText.Length==0?"":" — "+row.ThicknessText);
    }
}
