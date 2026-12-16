using System;
using System.Collections.Generic;
using System.Linq;
namespace ARV.LayerFlag
{
    public struct Point2
    {
        public double X,Y;
        public Point2(double x,double y) { X=x; Y=y; }
        public static Point2 operator +(Point2 a,Point2 b) => new Point2(a.X+b.X,a.Y+b.Y);
        public static Point2 operator -(Point2 a,Point2 b) => new Point2(a.X-b.X,a.Y-b.Y);
        public static Point2 operator *(Point2 a,double b) => new Point2(a.X*b,a.Y*b);
        public double Length => Math.Sqrt(X*X+Y*Y);
        public double Dot(Point2 b) => X*b.X+Y*b.Y;
        public Point2 Unit => this*(1/Length);
    }
    public struct Segment2
    {
        public Point2 A,B;
        public Segment2(Point2 a,Point2 b) { A=a; B=b; }
    }
    public sealed class ArrowShape
    {
        public Point2 Tip,Base;
        public double StemLength, HeadDepth, HeadHalfWidth;
        public Point2 Direction => (Tip-Base).Unit;
    }
    public static class ArrowGeometry
    {
        public static ArrowShape FindForPlacement(IList<Segment2> source,double tolerance,Point2? wanted,double expectedStemLength)
        {
            // Family formulas can make the visible shaft differ from its nominal parameter.
            // Prefer the known length, then use a fully validated geometric arrow and table junction.
            return Find(source,tolerance,wanted,expectedStemLength)??Find(source,tolerance,wanted);
        }
        public static ArrowShape Find(IList<Segment2> source, double tolerance, Point2? wanted = null, double? expectedStemLength = null)
        {
            var lines = new List<Segment2>();
            foreach (var line in source)
                if ((line.B - line.A).Length > tolerance && !lines.Any(l =>
                    ((l.A - line.A).Length <= tolerance && (l.B - line.B).Length <= tolerance) ||
                    ((l.B - line.A).Length <= tolerance && (l.A - line.B).Length <= tolerance))) lines.Add(line);
            ArrowShape best = null;
            foreach (var tip in lines.SelectMany(l => new[] { l.A, l.B }))
            {
                var ends = new List<Point2>();
                foreach (var line in lines)
                {
                    Point2? end = null;
                    if ((line.A - tip).Length <= tolerance) end = line.B;
                    else if ((line.B - tip).Length <= tolerance) end = line.A;
                    if (end.HasValue && (end.Value - tip).Length > tolerance && !ends.Any(p => (p - end.Value).Length <= tolerance)) ends.Add(end.Value);
                }
                for (int i = 0; i < ends.Count; i++) for (int j = i + 1; j < ends.Count; j++)
                {
                    var a = ends[i] - tip; var b = ends[j] - tip;
                    double armsDot = a.Unit.Dot(b.Unit);
                    bool closedHead=lines.Any(l=>((l.A-ends[i]).Length<=tolerance&&(l.B-ends[j]).Length<=tolerance)||((l.B-ends[i]).Length<=tolerance&&(l.A-ends[j]).Length<=tolerance));
                    if (armsDot < -0.75 || armsDot >= 0.99999 || armsDot > 0.9&&!closedHead || Math.Max(a.Length, b.Length) > Math.Min(a.Length, b.Length) * 1.25) continue;
                    var rear = (a.Unit + b.Unit).Unit;
                    if (wanted.HasValue && (rear * -1).Dot(wanted.Value.Unit) < 0.995) continue;
                    double depth = Math.Max(a.Dot(rear), b.Dot(rear));
                    double halfWidth = Math.Max((a - rear * a.Dot(rear)).Length, (b - rear * b.Dot(rear)).Length);
                    if(halfWidth<=tolerance)continue;
                    // Стержень бывает разрезан на части или начинается у основания
                    // залитой головки. Соединяем только непрерывные участки на её оси.
                    var spans = new List<Segment2>();
                    foreach (var line in lines)
                    {
                        var da = line.A - tip; var db = line.B - tip;
                        double sa = da.Dot(rear), sb = db.Dot(rear);
                        if ((da - rear * sa).Length > tolerance || (db - rear * sb).Length > tolerance || Math.Min(sa, sb) < -tolerance) continue;
                        spans.Add(new Segment2(new Point2(Math.Min(sa, sb), 0), new Point2(Math.Max(sa, sb), 0)));
                    }
                    double reach = depth;
                    foreach (var span in spans.OrderBy(l => l.A.X))
                        if (span.A.X <= reach + tolerance) reach = Math.Max(reach, span.B.X);
                    if (expectedStemLength.HasValue)
                    { if (expectedStemLength.Value <= 0 || spans.Count == 0 || reach + tolerance < expectedStemLength.Value) continue; }
                    else if (reach < Math.Max(a.Length, b.Length) * 2.5) continue;
                    // Начало стрелки может быть внутри длинной линии боковины таблицы.
                    // Обычные разрывы стержня не являются началом стрелки.
                    double stemLength = reach;
                    foreach (var line in lines)
                    {
                        if (Math.Abs((line.B - line.A).Unit.Dot(rear)) > 0.8) continue;
                        foreach (var point in new[] { line.A, line.B })
                        {
                            var d = point - tip; double along = d.Dot(rear);
                            if (along > depth * 1.5 + tolerance && along < stemLength && (d - rear * along).Length <= tolerance) stemLength = along;
                        }
                    }
                    if (expectedStemLength.HasValue)
                    {
                        double expected = expectedStemLength.Value;
                        var joints = spans.SelectMany(l => new[] { l.A.X, l.B.X }).Where(x => x > tolerance && x <= reach + tolerance).ToList();
                        if (joints.Count == 0) continue;
                        double joint = joints.OrderBy(x => Math.Abs(x - expected)).First();
                        if (Math.Abs(joint - expected) > Math.Max(tolerance * 2, expected * 0.02)) continue;
                        stemLength = joint;
                    }
                    var candidate = new ArrowShape { Tip = tip, Base = tip + rear * stemLength, StemLength = stemLength, HeadDepth = depth, HeadHalfWidth = halfWidth };
                    if (!BodyBehind(lines, candidate, tolerance)) continue;
                    if (best == null || candidate.StemLength > best.StemLength) best = candidate;
                }
            }
            return best;
        }
        public static bool BodyBehind(IList<Segment2> lines, ArrowShape shape, double tolerance)
        {
            var rear = shape.Direction * -1;
            foreach (var point in lines.SelectMany(l => new[] { l.A, l.B }))
            {
                var delta = point - shape.Tip;
                double along = delta.Dot(rear), across = (delta - rear * along).Length;
                // Задняя сторона залитой головки и промежуточные точки стержня
                // лежат впереди таблицы и не должны отклонять правильную стрелку.
                bool onShaft = along >= -tolerance && along <= shape.StemLength + tolerance && across <= tolerance;
                bool inHead = along >= -tolerance && along <= shape.HeadDepth + tolerance && across <= shape.HeadHalfWidth + tolerance;
                if (!onShaft && !inHead && (point - shape.Base).Dot(shape.Direction) > tolerance) return false;
            }
            return true;
        }
    }
}
