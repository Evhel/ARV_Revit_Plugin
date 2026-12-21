using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.Productivity
{
    // Only exposed strip ends change; all planes and the upper shared edge stay fixed.
    internal static class WaterproofingEnds
    {
        private const double Eps=1e-8;
        internal const double Limit=5.0/304.8;
        internal sealed class Change
        {
            internal readonly Dictionary<int,IList<CurveLoop>> Loops=new Dictionary<int,IList<CurveLoop>>();
            internal int Steps,Skipped,RoundedEnds;
            internal readonly HashSet<int> Merged = new HashSet<int>();
            internal double MaxMove;
        }
        private sealed class Candidate
        {
            internal int Platform,Slope;
            internal IList<CurveLoop> FlatLoops,SlopeLoops;
            internal double Move;
        }
        internal static Change Create(IList<PlanarFace> faces,Func<Curve,string> key,double shortEdge,IEnumerable<string> protectedEdges=null)
        {
            var loops=faces.Select(f=>f.GetEdgesAsCurveLoops().Select(l=>l.ToList()).ToList()).ToList();
            var uses=loops.SelectMany(ll=>ll.SelectMany(l=>l)).Select(key).Concat(protectedEdges??Enumerable.Empty<string>()).GroupBy(k=>k).ToDictionary(g=>g.Key,g=>g.Count());
            var candidates=new List<Candidate>();var result=new Change();
            for(int p=0;p<faces.Count;p++)
            {
                if(faces[p].FaceNormal.Z>-1+1e-10||loops[p].Count!=1)continue;
                var flat=loops[p][0];
                var shared=Enumerable.Range(0,flat.Count).Where(i=>uses[key(flat[i])]>1).ToList();
                if(shared.Count!=1||!(flat[shared[0]] is Line))continue;
                var bottom=flat[shared[0]];
                for(int s=0;s<faces.Count;s++)
                {
                    if(s==p||faces[s].FaceNormal.Z>=-1e-6||faces[s].FaceNormal.Z<=-1+1e-8||loops[s].Count!=1)continue;
                    var slope=loops[s][0];int lower=slope.FindIndex(c=>key(c)==key(bottom));
                    if(lower<0)continue;
                    var joined=Enumerable.Range(0,slope.Count).Where(i=>uses[key(slope[i])]>1).ToList();
                    if(joined.Count!=2)continue;
                    int upperIndex=joined.Single(i=>i!=lower);var upper=slope[upperIndex];
                    if(!(upper is Line)||upper.GetEndPoint(0).Z<=bottom.GetEndPoint(0).Z+shortEdge||Math.Abs(upper.GetEndPoint(0).Z-upper.GetEndPoint(1).Z)>Eps)continue;
                    string upperKey=key(upper);
                    if(!Enumerable.Range(0,faces.Count).Any(i=>i!=s&&i!=p&&faces[i].FaceNormal.Z<-1+1e-10&&loops[i].SelectMany(l=>l).Any(c=>key(c)==upperKey)))continue;
                    var candidate=Make(faces[p],faces[s],flat,slope,shared[0],lower,upperIndex,p,s,shortEdge);
                    if(candidate==null){result.Skipped++;continue;}
                    candidates.Add(candidate);
                }
            }
            var duplicate=candidates.SelectMany(c=>new[]{c.Platform,c.Slope}).GroupBy(i=>i).Where(g=>g.Count()>1).Select(g=>g.Key).ToList();
            foreach(var c in candidates)
            {
                if(duplicate.Contains(c.Platform)||duplicate.Contains(c.Slope)){result.Skipped++;continue;}
                result.Loops.Add(c.Platform,c.FlatLoops);result.Loops.Add(c.Slope,c.SlopeLoops);
                result.Steps++;result.MaxMove=Math.Max(result.MaxMove,c.Move);
            }
            StraightenRoundedEnds(faces, loops, uses, key, shortEdge, result);
            return result;
        }

        private static void StraightenRoundedEnds(IList<PlanarFace> faces, List<List<List<Curve>>> loops,
            IDictionary<string, int> uses, Func<Curve, string> key, double shortEdge, Change result)
        {
            for (int p = 0; p < faces.Count; p++)
            {
                if (result.Loops.ContainsKey(p) || faces[p].FaceNormal.Z > -1 + 1e-10 || loops[p].Count != 1)
                    continue;

                var boundary = loops[p][0];
                var shared = boundary.OfType<Line>().Where(c => uses[key(c)] == 2).ToList();
                if (shared.Count != 2 || boundary.Count != 6 || boundary.Count(c => c is Arc) != 2)
                    continue;
                var replacement = boundary.ToArray();
                var neighbours = new List<int>();
                double maxMove = 0;
                int corrected = 0;
                for (int i = 0; i < boundary.Count; i++)
                {
                    var arc = boundary[i] as Arc;
                    if (arc == null || !arc.IsBound || uses[key(arc)] != 1) continue;
                    var previous = boundary[(i + boundary.Count - 1) % boundary.Count];
                    var next = boundary[(i + 1) % boundary.Count];
                    if (!(previous is Line) || !(next is Line)) continue;
                    bool previousShared = shared.Contains(previous), nextShared = shared.Contains(next);
                    if (previousShared == nextShared || uses[key(previousShared ? next : previous)] != 1) continue;
                    var a = previous.GetEndPoint(1);
                    var b = next.GetEndPoint(0);
                    // Retain every straight edge, including the two seams. Small endpoint
                    // differences can arise when Revit tessellates a trimmed analytical arc.
                    double endpointMove = Math.Max(a.DistanceTo(arc.GetEndPoint(0)), b.DistanceTo(arc.GetEndPoint(1)));
                    if (a.DistanceTo(b) < shortEdge || endpointMove > Limit) continue;
                    var seam = previousShared ? previous : next;
                    var junction = previousShared ? a : b;
                    var outer = previousShared ? b : a;
                    var slope = Enumerable.Range(0, faces.Count).Where(s => s != p &&
                        faces[s].FaceNormal.Z < -1e-6 && faces[s].FaceNormal.Z > -1 + 1e-8 &&
                        !result.Loops.ContainsKey(s) && loops[s].Count == 1 &&
                        loops[s][0].Any(c => key(c) == key(seam))).ToList();
                    if (slope.Count != 1 || !HasAlignedSide(loops[slope[0]][0], uses, key, junction, outer))
                        continue;
                    var chord = Line.CreateBound(a, b);
                    double deviation = Math.Max(endpointMove, CurveBound(arc, chord));
                    if (double.IsNaN(deviation) || deviation > Limit) continue;
                    replacement[i] = chord;
                    neighbours.Add(slope[0]);
                    maxMove = Math.Max(maxMove, deviation);
                    corrected++;
                }
                if (corrected != 2 || !Connected(replacement.ToList()) || HasCrossing(replacement) ||
                    Area(boundary, faces[p].FaceNormal) * Area(replacement, faces[p].FaceNormal) <= 0)
                    continue;
                if (MergeStrip(faces, loops, uses, key, p, neighbours, shortEdge, result))
                    continue;
                result.Loops.Add(p, new[] { CurveLoop.Create(replacement) });
                result.RoundedEnds += corrected;
                result.MaxMove = Math.Max(result.MaxMove, maxMove);
            }
        }

        // A seam across a single plane can leave a sliver when Revit offsets the roof.
        // Join the two coplanar pieces and square both ends against the upper edge.
        private static bool MergeStrip(IList<PlanarFace> faces, List<List<List<Curve>>> loops,
            IDictionary<string, int> uses, Func<Curve,string> key, int p, List<int> neighbours,
            double shortEdge, Change result)
        {
            int s = neighbours[0], other = neighbours[1];
            if (s == other || faces[s].FaceNormal.DistanceTo(faces[other].FaceNormal) > 1e-10 ||
                result.Merged.Contains(s) || result.Merged.Contains(other)) return false;
            var flat = loops[p][0];
            int start = flat.FindIndex(c => uses[key(c)] == 2 &&
                uses[key(flat[(flat.IndexOf(c) + 1) % flat.Count])] == 2);
            if (start < 0) return false;
            flat = Rotate(flat, start);
            var halves = neighbours.Select(i => loops[i][0]).ToList();
            if (halves.Any(h => h.Count != 4 || h.Any(c => !(c is Line)))) return false;
            var common = halves[0].Select(key).Intersect(halves[1].Select(key)).ToList();
            if (common.Count != 1 || uses[common[0]] != 2) return false;
            var perimeter = halves.SelectMany(h => h).Where(c => key(c) != common[0]).ToList();
            var ordered = new List<Curve>();
            var point = flat[1].GetEndPoint(1);
            while (perimeter.Count > 0)
            {
                var next = perimeter.Where(c => c.GetEndPoint(0).DistanceTo(point) < Eps).ToList();
                if (next.Count != 1) return false;
                ordered.Add(next[0]);
                perimeter.Remove(next[0]);
                point = next[0].GetEndPoint(1);
            }
            if (key(ordered[0]) != key(flat[1]) || key(ordered[1]) != key(flat[0]) ||
                uses[key(ordered[3])] != 2 || uses[key(ordered[4])] != 2) return false;
            foreach (var edge in ordered.Skip(3).Take(2))
                if (!Enumerable.Range(0, faces.Count).Any(i => i != p && faces[i].FaceNormal.Z < -1 + 1e-10 &&
                    loops[i].SelectMany(l => l).Any(c => key(c) == key(edge)))) return false;
            var lower = Line.CreateBound(flat[0].GetEndPoint(0), flat[1].GetEndPoint(1));
            var upper = Line.CreateBound(ordered[3].GetEndPoint(0), ordered[4].GetEndPoint(1));
            if (SegmentDistance(flat[0].GetEndPoint(1), lower) > Eps ||
                SegmentDistance(ordered[3].GetEndPoint(1), upper) > Eps ||
                upper.GetEndPoint(0).Z <= lower.GetEndPoint(0).Z + shortEdge) return false;
            var platform = new List<Curve> { lower };
            platform.AddRange(flat.Skip(2));
            var slope = new List<Curve> { lower.CreateReversed(), ordered[2], upper, ordered[5] };
            var candidate = Make(faces[p], faces[s], platform, slope, 0, 0, 2, p, s, shortEdge);
            if (candidate == null) return false;
            var corrected = candidate.SlopeLoops[0].ToList();
            corrected.RemoveAt(2);
            corrected.InsertRange(2, ordered.Skip(3).Take(2));
            result.Loops.Add(p, candidate.FlatLoops);
            result.Loops.Add(s, new[] { CurveLoop.Create(corrected) });
            result.Merged.Add(other);
            result.MaxMove = Math.Max(result.MaxMove, candidate.Move);
            result.Steps++;
            result.RoundedEnds += 2;
            return true;
        }

        private static bool HasCrossing(IList<Curve> boundary)
        {
            for (int i = 0; i < boundary.Count; i++)
                for (int j = i + 2; j < boundary.Count; j++)
                {
                    if (i == 0 && j == boundary.Count - 1) continue;
                    var first = boundary[i];
                    var second = boundary[j];
                    var a = first.GetEndPoint(0);
                    var b = first.GetEndPoint(1);
                    var c = second.GetEndPoint(0);
                    var d = second.GetEndPoint(1);
                    if (SegmentDistance(a, second) < Eps || SegmentDistance(b, second) < Eps ||
                        SegmentDistance(c, first) < Eps || SegmentDistance(d, first) < Eps) return true;
                    if (Math.Sign((b - a).CrossProduct(c - a).Z) != Math.Sign((b - a).CrossProduct(d - a).Z) &&
                        Math.Sign((d - c).CrossProduct(a - c).Z) != Math.Sign((d - c).CrossProduct(b - c).Z)) return true;
                }
            return false;
        }

        private static bool HasAlignedSide(IEnumerable<Curve> slope, IDictionary<string, int> uses,
            Func<Curve, string> key, XYZ junction, XYZ outer)
        {
            var delta = outer - junction;
            var chordDirection = new XYZ(delta.X, delta.Y, 0).Normalize();
            return slope.OfType<Line>().Where(c => uses[key(c)] == 1).Any(side =>
            {
                var start = side.GetEndPoint(0);
                var finish = side.GetEndPoint(1);
                XYZ upper = start.DistanceTo(junction) < Eps ? finish :
                    finish.DistanceTo(junction) < Eps ? start : null;
                if (upper == null || upper.Z <= junction.Z + Eps) return false;
                var run = new XYZ(upper.X - junction.X, upper.Y - junction.Y, 0);
                return run.DotProduct(chordDirection) < -Eps &&
                    run.CrossProduct(chordDirection).GetLength() <= Limit;
            });
        }
        private static List<Curve> Rotate(List<Curve> input,int start)=>input.Skip(start).Concat(input.Take(start)).ToList();
        private static Candidate Make(PlanarFace platform,PlanarFace slopeFace,List<Curve> flat,List<Curve> slope,int sharedIndex,int lowerIndex,int upperIndex,int p,int s,double shortEdge)
        {
            flat=Rotate(flat,sharedIndex);slope=Rotate(slope,lowerIndex);upperIndex=(upperIndex-lowerIndex+slope.Count)%slope.Count;
            if(flat.Count<4||slope.Count<4||upperIndex<2||upperIndex>slope.Count-2)return null;
            if(!Connected(flat)||!Connected(slope))return null;
            var a=flat[0].GetEndPoint(0);var b=flat[0].GetEndPoint(1);var t=(b-a).Normalize();var upper=slope[upperIndex];
            if(Math.Abs(t.Z)>1e-10||Math.Abs(t.DotProduct(platform.FaceNormal))>1e-10||Math.Abs(t.DotProduct(slopeFace.FaceNormal))>1e-10)return null;
            if(t.CrossProduct((upper.GetEndPoint(1)-upper.GetEndPoint(0)).Normalize()).GetLength()>1e-10)return null;
            var outer=Enumerable.Range(1,flat.Count-1).Where(i=>flat[i] is Line&&t.CrossProduct((flat[i].GetEndPoint(1)-flat[i].GetEndPoint(0)).Normalize()).GetLength()<1e-10).ToList();
            if(outer.Count==0||outer[0]<2||outer.Last()>flat.Count-2||outer.Last()-outer[0]+1!=outer.Count)return null;
            var outerB=flat[outer[0]].GetEndPoint(0);var outerA=flat[outer.Last()].GetEndPoint(1);
            if(outer.Any(i=>flat[i].Tessellate().Any(v=>(v-outerB).CrossProduct(t).GetLength()>Eps)))return null;
            var upperEnds=new[]{upper.GetEndPoint(0),upper.GetEndPoint(1)};
            var anchors=new[]{a,b}.Select(v=>upperEnds.OrderBy(u=>Math.Abs((u-v).DotProduct(t))).First()).ToArray();
            if(anchors[0].DistanceTo(anchors[1])<shortEdge)return null;
            var old=new[]{a,b,outerB,outerA};var moved=new XYZ[4];
            for(int i=0;i<4;i++)
            {
                var anchor=anchors[i==0||i==3?0:1];moved[i]=old[i]+t*((anchor-old[i]).DotProduct(t));
                if(old[i].DistanceTo(moved[i])>Limit||Math.Abs((moved[i]-platform.Origin).DotProduct(platform.FaceNormal))>Eps)return null;
            }
            var flatNew=Lines(moved,shortEdge);if(flatNew==null)return null;
            var start=slope[0].GetEndPoint(0);var end=slope[0].GetEndPoint(1);
            bool forward=start.DistanceTo(a)<Eps&&end.DistanceTo(b)<Eps;
            if(!forward&&!(start.DistanceTo(b)<Eps&&end.DistanceTo(a)<Eps))return null;
            var slopePoints=forward?new[]{moved[0],moved[1],anchors[1],anchors[0]}:new[]{moved[1],moved[0],anchors[0],anchors[1]};
            if(slopePoints.Any(v=>Math.Abs((v-slopeFace.Origin).DotProduct(slopeFace.FaceNormal))>Eps))return null;
            var slopeNew=Lines(slopePoints,shortEdge);if(slopeNew==null)return null;
            // Reuse the native upper edge and leave its neighbour untouched.
            if(slopeNew[2].GetEndPoint(0).DistanceTo(upper.GetEndPoint(0))<1e-12&&slopeNew[2].GetEndPoint(1).DistanceTo(upper.GetEndPoint(1))<1e-12)slopeNew[2]=upper;
            else if(slopeNew[2].GetEndPoint(0).DistanceTo(upper.GetEndPoint(1))<1e-12&&slopeNew[2].GetEndPoint(1).DistanceTo(upper.GetEndPoint(0))<1e-12)slopeNew[2]=upper.CreateReversed();
            else return null;
            if(Area(flatNew,platform.FaceNormal)*Area(flat,platform.FaceNormal)<=0||Area(slopeNew,slopeFace.FaceNormal)*Area(slope,slopeFace.FaceNormal)<=0)return null;
            var flatChains=new[]{flat.Take(1).ToList(),flat.Skip(1).Take(outer[0]-1).ToList(),flat.Skip(outer[0]).Take(outer.Count).ToList(),flat.Skip(outer.Last()+1).ToList()};
            var slopeChains=new[]{slope.Take(1).ToList(),slope.Skip(1).Take(upperIndex-1).ToList(),slope.Skip(upperIndex).Take(1).ToList(),slope.Skip(upperIndex+1).ToList()};
            double deviation=Math.Max(ContourBound(flatChains,flatNew),ContourBound(slopeChains,slopeNew));
            if(double.IsNaN(deviation)||double.IsInfinity(deviation)||deviation>Limit)return null;
            return new Candidate{Platform=p,Slope=s,FlatLoops=new[]{CurveLoop.Create(flatNew)},SlopeLoops=new[]{CurveLoop.Create(slopeNew)},Move=deviation};
        }
        private static bool Connected(List<Curve> curves)=>Enumerable.Range(0,curves.Count).All(i=>curves[i].GetEndPoint(1).DistanceTo(curves[(i+1)%curves.Count].GetEndPoint(0))<Eps);
        private static List<Curve> Lines(XYZ[] points,double shortEdge)
        {
            var curves=new List<Curve>();
            for(int i=0;i<points.Length;i++)
            {
                var a=points[i];var b=points[(i+1)%points.Length];if(a.DistanceTo(b)<shortEdge)return null;curves.Add(Line.CreateBound(a,b));
            }
            return curves;
        }
        private static double Area(IEnumerable<Curve> curves,XYZ normal)
        {
            var points=curves.SelectMany(c=>c.Tessellate().Take(c.Tessellate().Count-1)).ToList();var origin=points[0];double area=0;
            for(int i=0;i<points.Count;i++)area+=(points[i]-origin).CrossProduct(points[(i+1)%points.Count]-origin).DotProduct(normal);
            return area*.5;
        }
        // Connected chains within D of a straight segment also cover its projections
        // between their endpoints. Corresponding endpoint distances bound extensions.
        private static double ContourBound(IList<Curve>[] chains,List<Curve> target)
        {
            double maximum=0;
            for(int i=0;i<4;i++)
            {
                var chain=chains[i];if(chain.Count==0)return double.PositiveInfinity;
                maximum=Math.Max(maximum,chain[0].GetEndPoint(0).DistanceTo(target[i].GetEndPoint(0)));
                maximum=Math.Max(maximum,chain.Last().GetEndPoint(1).DistanceTo(target[i].GetEndPoint(1)));
                foreach(var curve in chain)maximum=Math.Max(maximum,CurveBound(curve,target[i]));
            }
            return maximum;
        }
        private static double SegmentDistance(XYZ p,Curve line)
        {
            var a=line.GetEndPoint(0);var d=line.GetEndPoint(1)-a;double k=Math.Max(0,Math.Min(1,(p-a).DotProduct(d)/d.DotProduct(d)));return p.DistanceTo(a+d*k);
        }
        private static double CurveBound(Curve curve,Curve target)
        {
            double maximum=Math.Max(SegmentDistance(curve.GetEndPoint(0),target),SegmentDistance(curve.GetEndPoint(1),target));if(curve is Line)return maximum;
            var arc=curve as Arc;if(arc==null||!arc.IsBound)return double.PositiveInfinity;
            var a=target.GetEndPoint(0);var b=target.GetEndPoint(1);var direction=(b-a).Normalize();
            if(Math.Abs(arc.Normal.DotProduct(direction))>1e-10)return double.PositiveInfinity;
            var transverse=arc.Normal.CrossProduct(direction).Normalize();var center=arc.Center;double radius=arc.Radius;
            var points=new List<XYZ>{center+transverse*radius,center-transverse*radius};
            foreach(var end in new[]{a,b})
            {
                var v=end-center;if(v.GetLength()>Eps){v=v.Normalize()*radius;points.Add(center+v);points.Add(center-v);}
                double k=(end-center).DotProduct(direction)/radius;
                if(Math.Abs(k)<=1)
                {
                    var along=direction*(k*radius);var across=transverse*(radius*Math.Sqrt(Math.Max(0,1-k*k)));
                    points.Add(center+along+across);points.Add(center+along-across);
                }
            }
            foreach(var point in points)using(var projection=arc.Project(point))
            {
                if(projection==null||projection.Distance>Eps)continue;double k=arc.ComputeNormalizedParameter(projection.Parameter);
                if(k>=0&&k<=1)maximum=Math.Max(maximum,SegmentDistance(projection.XYZPoint,target));
            }
            return maximum;
        }
    }
}
