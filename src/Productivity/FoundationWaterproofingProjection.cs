using System;
using System.Collections.Generic;
using System.Linq;

namespace ARV.Productivity
{
    // Proves that bounded planar regions do not overlap in XY. Native curves are
    // retained by the caller; these analytical projections are used only for the test.
    internal static class WaterproofingProjection
    {
        // Arithmetic contact tolerance in feet, ~0.3 nanometres. No geometry is snapped.
        internal const double Epsilon = 1e-9;
        private const double Tau = 2 * Math.PI;

        internal sealed class Boundary
        {
            internal bool Circular;
            internal double AX, AY, BX, BY, CX, CY, Radius, Start, Sweep;
            internal static Boundary Line(double ax, double ay, double bx, double by)
            { return new Boundary { AX = ax, AY = ay, BX = bx, BY = by }; }
            internal static Boundary Arc(double cx, double cy, double radius, double start, double sweep)
            {
                return new Boundary { Circular = true, CX = cx, CY = cy, Radius = radius, Start = start, Sweep = sweep,
                    AX = cx + radius * Math.Cos(start), AY = cy + radius * Math.Sin(start),
                    BX = cx + radius * Math.Cos(start + sweep), BY = cy + radius * Math.Sin(start + sweep) };
            }
            internal bool Valid => new[] { AX, AY, BX, BY, CX, CY, Radius, Start, Sweep }.All(Finite) &&
                (Circular ? Radius > Epsilon && Math.Abs(Sweep) > 0 && Math.Abs(Sweep) <= Tau :
                Math.Sqrt((BX - AX) * (BX - AX) + (BY - AY) * (BY - AY)) > Epsilon);
            internal bool Contains(double x, double y)
            {
                if (!Circular) return true;
                double angle = Math.Atan2(y - CY, x - CX);
                double delta = Sweep >= 0 ? angle - Start : Start - angle;
                delta = (delta % Tau + Tau) % Tau;
                return delta <= Math.Abs(Sweep) + 1e-12 || Tau - delta <= 1e-12;
            }
            internal IEnumerable<double> CriticalX()
            {
                yield return AX; yield return BX;
                if (!Circular) yield break;
                if (Contains(CX - Radius, CY)) yield return CX - Radius;
                if (Contains(CX + Radius, CY)) yield return CX + Radius;
            }
            internal IEnumerable<double> CriticalY()
            {
                yield return AY; yield return BY;
                if (!Circular) yield break;
                if (Contains(CX, CY - Radius)) yield return CY - Radius;
                if (Contains(CX, CY + Radius)) yield return CY + Radius;
            }
            internal void Crossings(double x, List<double> ys)
            {
                if (!Circular)
                {
                    if (x > Math.Min(AX, BX) && x < Math.Max(AX, BX))
                        ys.Add(AY + (BY - AY) * ((x - AX) / (BX - AX)));
                    return;
                }
                double dx = x - CX, squared = Radius * Radius - dx * dx;
                if (squared <= 0) return; // X extrema are slab boundaries, never an interior sample.
                double dy = Math.Sqrt(squared);
                if (Contains(x, CY - dy)) ys.Add(CY - dy);
                if (Contains(x, CY + dy)) ys.Add(CY + dy);
            }
        }

        internal static bool AreDisjoint(IList<IList<Boundary>> regions)
        {
            if (regions == null || regions.Count == 0 || regions.Any(r => r == null || r.Count == 0 || r.Any(c => c == null || !c.Valid))) return false;
            for (int i = 0; i < regions.Count; i++)
                for (int j = 0; j < i; j++)
                    if (!Disjoint(regions[i], regions[j])) return false;
            return true;
        }

        private static bool Disjoint(IList<Boundary> first, IList<Boundary> second)
        {
            var xs = first.SelectMany(c => c.CriticalX()).ToList();
            var otherXs = second.SelectMany(c => c.CriticalX()).ToList();
            double left = Math.Max(xs.Min(), otherXs.Min()), right = Math.Min(xs.Max(), otherXs.Max());
            if (right - left <= Epsilon) return true;
            var ys = first.SelectMany(c => c.CriticalY()).ToList();
            var otherYs = second.SelectMany(c => c.CriticalY()).ToList();
            if (Math.Min(ys.Max(), otherYs.Max()) - Math.Max(ys.Min(), otherYs.Min()) <= Epsilon) return true;
            xs.AddRange(otherXs);
            // Every change in vertical ordering occurs at an endpoint, a vertical
            // tangent, or an intersection. Sampling each resulting open slab is exact
            // for segments/circular arcs, unlike sampling vertices or a fixed grid.
            foreach (var a in first)
                foreach (var b in second) Intersections(a, b, xs);
            xs = xs.Where(x => x >= left && x <= right).Concat(new[] { left, right }).Distinct().OrderBy(x => x).ToList();
            for (int k = 1; k < xs.Count; k++)
            {
                if (xs[k] - xs[k - 1] <= Epsilon) continue;
                double x = xs[k - 1] + (xs[k] - xs[k - 1]) / 2;
                var a = new List<double>(); var b = new List<double>();
                foreach (var edge in first) edge.Crossings(x, a);
                foreach (var edge in second) edge.Crossings(x, b);
                a.Sort(); b.Sort();
                // An invalid/ambiguous contour must keep the original Boolean path.
                if (a.Count % 2 != 0 || b.Count % 2 != 0 || a.Any(v => !Finite(v)) || b.Any(v => !Finite(v))) return false;
                for (int i = 0; i < a.Count; i += 2)
                    for (int j = 0; j < b.Count; j += 2)
                        if (Math.Min(a[i + 1], b[j + 1]) - Math.Max(a[i], b[j]) > Epsilon) return false;
            }
            return true;
        }

        private static void Intersections(Boundary a, Boundary b, List<double> xs)
        {
            if (!a.Circular && !b.Circular)
            {
                double ax = a.BX - a.AX, ay = a.BY - a.AY, bx = b.BX - b.AX, by = b.BY - b.AY;
                double denominator = ax * by - ay * bx;
                if (denominator == 0) return; // Collinear overlap is already split at endpoints.
                double dx = b.AX - a.AX, dy = b.AY - a.AY;
                double t = (dx * by - dy * bx) / denominator, u = (dx * ay - dy * ax) / denominator;
                if (t >= 0 && t <= 1 && u >= 0 && u <= 1) xs.Add(a.AX + t * ax);
                return;
            }
            if (!a.Circular || !b.Circular)
            {
                var line = a.Circular ? b : a; var arc = a.Circular ? a : b;
                double dx = line.BX - line.AX, dy = line.BY - line.AY, length2 = dx * dx + dy * dy;
                double t = ((arc.CX - line.AX) * dx + (arc.CY - line.AY) * dy) / length2;
                double px = line.AX + t * dx, py = line.AY + t * dy;
                double squared = arc.Radius * arc.Radius - (px - arc.CX) * (px - arc.CX) - (py - arc.CY) * (py - arc.CY);
                if (squared < 0) return;
                double shift = Math.Sqrt(squared / length2);
                foreach (double parameter in new[] { t - shift, t + shift })
                    if (parameter >= 0 && parameter <= 1)
                    {
                        double x = line.AX + parameter * dx, y = line.AY + parameter * dy;
                        if (arc.Contains(x, y)) xs.Add(x);
                    }
                return;
            }
            double cx = b.CX - a.CX, cy = b.CY - a.CY, distance2 = cx * cx + cy * cy;
            if (distance2 == 0) return; // Concentric/coincident arcs need no additional cuts.
            double distance = Math.Sqrt(distance2);
            if (distance > a.Radius + b.Radius || distance < Math.Abs(a.Radius - b.Radius)) return;
            double along = (a.Radius * a.Radius - b.Radius * b.Radius + distance2) / (2 * distance);
            double height2 = a.Radius * a.Radius - along * along;
            if (height2 < 0) return;
            double centerX = a.CX + along * cx / distance, centerY = a.CY + along * cy / distance;
            double offset = Math.Sqrt(height2);
            foreach (int sign in new[] { -1, 1 })
            {
                double x = centerX - sign * cy * offset / distance, y = centerY + sign * cx * offset / distance;
                if (a.Contains(x, y) && b.Contains(x, y)) xs.Add(x);
            }
        }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
