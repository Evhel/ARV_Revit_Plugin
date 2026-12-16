#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace ARV.Productivity
{
    internal static class ToolMath
    {
        internal static int CompareValues(string a,string b)
        {bool ax=decimal.TryParse(a.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out decimal x),by=decimal.TryParse(b.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out decimal y);if(ax&&by){int c=x.CompareTo(y);if(c!=0)return c;}else if(ax!=by)return ax?-1:1;return StringComparer.CurrentCultureIgnoreCase.Compare(a,b);}
        internal static List<string> FinishValues(IEnumerable<string> values)
        {var result=values.Where(v=>!string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();result.Sort(CompareValues);return result;}
        internal static string FilterToken(string value)=>new string((string.IsNullOrEmpty(value)?"(пусто)":value).Select(c=>"\\/:{}[]|;<>?`~".Contains(c)?'_':c).ToArray());
        internal static string ColorFilterName(string parameter,string category,string value)=>"_ARV_p_"+FilterToken(parameter)+"_"+FilterToken(category)+"_"+FilterToken(value);
        internal static string HostFilterName(string view,string mark,bool host)=>"_ARV_rh_Вид "+FilterToken(view)+"_"+FilterToken(mark)+"_"+(host?"Основа":"Арм");
        internal static byte[] Gradient(int index,int count,IList<byte[]> colors)
        {if(colors.Count<2||colors.Count>3)throw new ArgumentException("Нужно два или три граничных цвета.");double p=count<=1?0:(double)index/(count-1)*(colors.Count-1);int left=Math.Min((int)p,colors.Count-2);double ratio=p-left;return Enumerable.Range(0,3).Select(k=>(byte)Math.Round(colors[left][k]*(1-ratio)+colors[left+1][k]*ratio)).ToArray();}
        internal static int Whole(double value){if(value!=Math.Truncate(value))throw new ArgumentException("Введите целое число.");return checked((int)value);}
        internal static int SegmentCount(double length,double step){if(step<=0||length<=0)throw new ArgumentException("Длина и шаг должны быть положительными.");int count=(int)Math.Ceiling(length/step);if(count>1000)throw new ArgumentException("Больше 1000 сегментов. Увеличьте шаг дуги.");return Math.Max(1,count);}
        internal static List<T> Rotate<T>(IList<T> items,int offset){if(items.Count==0)return new List<T>();int at=((offset%items.Count)+items.Count)%items.Count;return items.Skip(at).Concat(items.Take(at)).ToList();}
        internal struct Rect
        {
            internal double Left,Bottom,Right,Top;internal double Width=>Right-Left;internal double Height=>Top-Bottom;
            internal Rect(double l,double b,double r,double t){Left=l;Bottom=b;Right=r;Top=t;}
            internal bool Intersects(Rect other,double gap)=>Left<other.Right+gap-1e-8&&Right>other.Left-gap+1e-8&&Bottom<other.Top+gap-1e-8&&Top>other.Bottom-gap+1e-8;
            internal Rect Union(Rect other)=>new Rect(Math.Min(Left,other.Left),Math.Min(Bottom,other.Bottom),Math.Max(Right,other.Right),Math.Max(Top,other.Top));
        }
        internal static Rect Pack(double width,double height,Rect frame,IList<Rect> occupied,double gap)
        {
            if(width<=0||height<=0)throw new ArgumentException("Недопустимые размеры экрана.");
            var xs=new[]{frame.Left}.Concat(occupied.Select(r=>r.Right+gap)).OrderBy(x=>x).ToList();var ys=new[]{frame.Top}.Concat(occupied.Select(r=>r.Bottom-gap)).OrderByDescending(y=>y).ToList();
            foreach(var y in ys)foreach(var x in xs){var r=new Rect(x,y-height,x+width,y);if(Fits(r.Left,r.Bottom,r.Right,r.Top,frame.Left,frame.Bottom,frame.Right,frame.Top)&&!occupied.Any(o=>o.Intersects(r,gap)))return r;}
            throw new InvalidOperationException("На листе нет свободного места без пересечений. Выберите другой формат или масштаб.");
        }
        internal static double DistanceSquared(double x,double y,double targetX,double targetY)=>(x-targetX)*(x-targetX)+(y-targetY)*(y-targetY);
        internal static string Coordinate(double feet)=>Math.Round(feet*304.8/0.01,MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
        internal static string Prefix(string value,int count)=>count>0&&value.Length>count?value.Substring(0,count):value;
        internal static byte[] Color(int index,int revision=0)
        {
            double h=(index*0.618033988749895+revision*0.17320508075688773)%1*6,s=0.68,v=0.88;int i=(int)h;double f=h-i,p=v*(1-s),q=v*(1-s*f),t=v*(1-s*(1-f));
            double[][] rgb={new[]{v,t,p},new[]{q,v,p},new[]{p,v,t},new[]{p,q,v},new[]{t,p,v},new[]{v,p,q}};return rgb[i].Select(n=>(byte)Math.Round(n*255)).ToArray();
        }
        internal static List<ArvId> DeleteCandidates(IEnumerable<IEnumerable<ArvId>> groups)=>groups.SelectMany(g=>g.OrderBy(id=>id).Skip(1)).ToList();
        internal static double RequiredHeight(IEnumerable<double> hits,double baseZ)
        {var above=hits.Where(z=>z>baseZ+1e-5).OrderBy(z=>z).ToList();if(above.Count==0)throw new InvalidOperationException("Над помещением не найден потолок или перекрытие.");return above[0]-baseZ;}
        internal static bool Fits(double left,double bottom,double right,double top,double frameLeft,double frameBottom,double frameRight,double frameTop)
            =>left>=frameLeft-1e-8&&bottom>=frameBottom-1e-8&&right<=frameRight+1e-8&&top<=frameTop+1e-8;
    }
}
