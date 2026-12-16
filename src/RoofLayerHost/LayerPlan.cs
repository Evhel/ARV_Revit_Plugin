using System;
using System.Collections.Generic;
using System.Linq;
namespace ARV.RoofLayerHost
{
    internal sealed class LayerPlan
    {
        internal int Index;internal double Before,Through,Width,Total;
        internal static LayerPlan Create(IList<double> widths,int index)
        {
            if(widths==null||widths.Count==0||index<0||index>=widths.Count)throw new InvalidOperationException("Некорректный выбор слоя.");
            if(widths.Any(w=>double.IsNaN(w)||double.IsInfinity(w)||w<0))throw new InvalidOperationException("Некорректная толщина слоя.");
            if(widths[index]<=1e-9)throw new InvalidOperationException("Мембрана нулевой толщины не имеет объёма для армирования.");
            return new LayerPlan{Index=index,Before=widths.Take(index).Sum(),Through=widths.Take(index+1).Sum(),Width=widths[index],Total=widths.Sum()};
        }
        internal static void CheckVolume(double value,double expected)
        {
            if(double.IsNaN(value)||double.IsInfinity(value)||value<=1e-9)throw new InvalidOperationException("Получен пустой объём слоя.");
            if(expected>1e-9&&Math.Abs(value-expected)>Math.Max(1e-7,expected*1e-4))
                throw new InvalidOperationException("Объём выделенного слоя не совпал с объёмом его материала в исходной крыше. Геометрия не загружена.");
        }
    }
}
