using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace ARV.LayerFlag
{
    public sealed class FamilyTextBlock
    {
        public List<string> Names=new List<string>(),Thicknesses=new List<string>();
        public List<bool> Lines=new List<bool>();
        public double WidthMm;
    }
    public static class FamilyTextLayout
    {
        public const int MaximumLines=64;
        public static string LineParameter(int index)=>"Показать линию "+index.ToString("00",CultureInfo.InvariantCulture);
        public static FamilyTextBlock Build(IList<LayerRow> rows,double maximumMm,bool wrap,Func<string,double> measure)
        {
            if(rows==null || rows.Count==0)throw new InvalidOperationException("Нет слоёв флажка.");
            RowLayout.Width(0,maximumMm);
            Func<string,double> width=text=>{double value=measure(text);if(double.IsNaN(value)||double.IsInfinity(value)||value<0)throw new InvalidOperationException("Не удалось измерить подписи флажка.");return value;};
            double thickness=rows.Max(row=>width(row.ThicknessText));
            double natural=rows.Max(row=>width(row.Name))+thickness+3;
            double total=wrap?Math.Min(maximumMm,Math.Max(15,natural)):Math.Max(15,natural);
            double available=total-thickness-3;
            if(available<=0)throw new InvalidOperationException("Толщина не помещается в ширину флажка. Увеличьте предел ширины.");
            var result=new FamilyTextBlock{WidthMm=total};
            foreach(var row in rows)
            {
                var parts=wrap?Split(row.Name,available,width):new List<string>{row.Name};
                for(int i=0;i<parts.Count;i++)
                {
                    bool last=i==parts.Count-1;result.Names.Add(parts[i]);
                    // NBSP не даёт метке потерять пустые начальные строки столбца.
                    result.Thicknesses.Add(last && row.ThicknessCellText.Length>0?row.ThicknessCellText:"\u00a0");result.Lines.Add(last);
                }
            }
            if(result.Names.Count>MaximumLines)throw new InvalidOperationException("Флажок требует "+result.Names.Count+" текстовых строк; поддержано до "+MaximumLines+". Увеличьте ширину или разделите состав.");
            return result;
        }
        private static List<string> Split(string text,double available,Func<string,double> width)
        {
            var words=(text??"-").Split((char[])null,StringSplitOptions.RemoveEmptyEntries);var result=new List<string>();string current="";
            foreach(string word in words)
            {
                string combined=current.Length==0?word:current+" "+word;
                if(width(combined)<=available){current=combined;continue;}
                if(current.Length>0){result.Add(current);current="";}
                if(width(word)<=available){current=word;continue;}
                // Деление длинных кодов по текстовым элементам Unicode, без потери символов.
                var iterator=StringInfo.GetTextElementEnumerator(word);
                while(iterator.MoveNext())
                {
                    string part=iterator.GetTextElement();
                    if(width(part)>available)throw new InvalidOperationException("Один символ материала не помещается в ширину флажка. Увеличьте предел.");
                    if(current.Length>0 && width(current+part)>available){result.Add(current);current="";}
                    current+=part;
                }
            }
            if(current.Length>0)result.Add(current);if(result.Count==0)result.Add("-");return result;
        }
    }
}
