using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    internal static class FoundationLayerProfile
    {
        internal const double JoinTolerance = 0.01 / 304.8;
        private const double LayerGap = 0.25 / 304.8;

        private static XYZ Joint(Curve incoming, Curve outgoing, XYZ normal, IList<XYZ> neighbours)
        {
            var a = incoming.GetEndPoint(1);
            var b = outgoing.GetEndPoint(0);
            var middle = (a + b) * 0.5;
            if (neighbours == null || a.DistanceTo(b) <= JoinTolerance) return middle;

            // Prefer a complete vertex from a neighbouring cap over averaging
            // the two slightly different trim parameters returned by Revit.
            var matches = neighbours.Where(p => p.DistanceTo(a) <= LayerGap && p.DistanceTo(b) <= LayerGap &&
                Math.Abs((p - middle).DotProduct(normal)) <= JoinTolerance).ToList();
            if (matches.Count > 0 && matches.All(p => p.DistanceTo(matches[0]) <= JoinTolerance))
                return matches[0];
            if (incoming is Line && outgoing is Line)
            {
                var u = (a - incoming.GetEndPoint(0)).Normalize();
                var v = (outgoing.GetEndPoint(1) - b).Normalize();
                double det = u.CrossProduct(v).DotProduct(normal);
                if (Math.Abs(det) > 1e-6)
                {
                    var cross = a + u * ((b - a).CrossProduct(v).DotProduct(normal) / det);
                    if (cross.DistanceTo(a) <= LayerGap && cross.DistanceTo(b) <= LayerGap) return cross;
                }
            }
            return middle;
        }

        // The native edge loop already supplies the topology and winding. Use a
        // single vertex for both sides of each joint, including the closing one.
        internal static CurveLoop Close(IList<Curve> edges, XYZ origin, XYZ normal, double shortEdge,
            IList<XYZ> neighbours = null)
        {
            if (edges.Count < 2 || edges.Any(c => !c.IsBound || (!(c is Line) && !(c is Arc))))
                throw new InvalidOperationException("Для слоя нужны замкнутые контуры из отрезков и ограниченных дуг.");
            var points = new XYZ[edges.Count];
            for (int i = 0; i < edges.Count; i++)
            {
                var incoming = edges[(i + edges.Count - 1) % edges.Count];
                var previous = incoming.GetEndPoint(1);
                var current = edges[i].GetEndPoint(0);
                var joint = Joint(incoming, edges[i], normal, neighbours);
                var point = joint - normal * (joint - origin).DotProduct(normal);
                double gap = previous.DistanceTo(current);
                double limit = neighbours == null ? JoinTolerance : LayerGap;
                if (gap > limit || point.DistanceTo(previous) > limit || point.DistanceTo(current) > limit ||
                    Math.Abs((previous - origin).DotProduct(normal)) > JoinTolerance ||
                    Math.Abs((current - origin).DotProduct(normal)) > JoinTolerance)
                    throw new InvalidOperationException("Стык перед ребром " + (i + 1) + ": зазор " +
                        (gap * 304.8).ToString("0.######") + " мм. Допуск стыка " +
                        (limit * 304.8).ToString("0.##") + " мм, отклонения от плоскости 0,01 мм.");
                points[i] = point;
            }
            var curves = new List<Curve>();
            for (int i = 0; i < edges.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % edges.Count];
                if (a.DistanceTo(b) <= shortEdge)
                    throw new InvalidOperationException("Ребро " + (i + 1) + " короче допуска Revit.");
                if (edges[i] is Line) curves.Add(Line.CreateBound(a, b));
                else
                {
                    var middle = edges[i].Evaluate(0.5, true);
                    curves.Add(Arc.Create(a, b, middle - normal * (middle - origin).DotProduct(normal)));
                }
            }
            return CurveLoop.Create(curves);
        }
    }
}
