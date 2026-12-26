using System;
using System.Collections.Generic;
using System.Linq;
using V=ARV.Productivity.GeneralLayerMesh.V;
using T=ARV.Productivity.GeneralLayerMesh.Triangle;

namespace ARV.Productivity
{
    // One planar profile per connected patch. All shells share the same top vertex
    // registry. Rejoin their artificial partition edges before creating Revit solids.
    internal static class LayerProfiles
    {
        internal sealed class Profile
        {
            internal List<List<V>> Loops=new List<List<V>>();
            internal List<T> Parts=new List<T>();
            internal double Depth,Area,MinEdge,Gap,Scale;
            internal List<V> Registry;
            internal List<int[]> Indices=new List<int[]>();
            internal V Normal;
            internal V BottomSample;
        }

        internal static List<Profile> Build(GeneralLayerMesh.Result result,double thickness,double accuracy)
        {
            var points=result.Shells.First().Vertices;
            int offset=points.Count/2;
            var ids=result.Shells.SelectMany(s=>s.Faces.Where(f=>f.Paint))
                .Select(f=>new[]{f.A-offset,f.B-offset,f.C-offset}).ToList();
            return Merge(points,ids,thickness,accuracy);
        }

        private static List<Profile> Merge(List<V> points,List<int[]> ids,double thickness,double accuracy)
        {
            var parts=ids.Select(i=>new T(points[i[0]],points[i[1]],points[i[2]])).ToList();
            var owners=new Dictionary<(int,int),int>();
            for(int i=0;i<ids.Count;i++)
                for(int k=0;k<3;k++)owners.Add((ids[i][k],ids[i][(k+1)%3]),i);
            var remaining=new HashSet<int>(Enumerable.Range(0,ids.Count));
            var profiles=new List<Profile>();
            foreach(int seed in remaining.OrderByDescending(i=>parts[i].Area).ToArray())
            {
                if(!remaining.Remove(seed))continue;
                var plane=parts[seed];
                var profile=new Profile{Registry=points,Depth=thickness/Math.Abs(plane.N.Z),Normal=plane.N};
                var next=new Dictionary<int,int>();
                var pending=new Queue<int>();
                pending.Enqueue(seed);
                while(pending.Count>0)
                {
                    int i=pending.Dequeue();
                    if(i!=seed&&!remaining.Contains(i))continue;
                    var ring=ids[i];
                    if(i!=seed)
                    {
                        if(plane.N.Dot(parts[i].N)<1-1e-8 ||
                           ring.Any(id=>Math.Abs(points[id].Z-plane.Z(points[id].X,points[id].Y))>accuracy/10))continue;
                        // Avoid a figure-eight boundary when holes touch at a point.
                        bool pinch=false;
                        for(int k=0;k<3;k++)
                        {
                            int a=ring[k],b=ring[(k+1)%3],c=ring[(k+2)%3];
                            int value,other;
                            if(next.TryGetValue(a,out value)&&value!=c&&
                               (!next.TryGetValue(b,out other)||other!=a))pinch=true;
                        }
                        if(pinch)continue;
                        remaining.Remove(i);
                    }
                    profile.Parts.Add(parts[i]);
                    profile.Indices.Add(ring);
                    var add=new List<(int,int)>();
                    for(int k=0;k<3;k++)
                    {
                        int a=ring[k],b=ring[(k+1)%3],target,neighbor;
                        if(next.TryGetValue(b,out target)&&target==a)next.Remove(b);
                        else add.Add((a,b));
                        if(owners.TryGetValue((b,a),out neighbor)&&remaining.Contains(neighbor))pending.Enqueue(neighbor);
                    }
                    foreach(var edge in add)next.Add(edge.Item1,edge.Item2);
                }
                while(next.Count>0)
                {
                    var loop=new List<V>();
                    int start=next.Keys.First(),id=start;
                    do
                    {
                        loop.Add(plane.Point(points[id]));
                        int old=id;id=next[id];next.Remove(old);
                    }while(id!=start);
                    // Eliminate subdivisions of straight edges only.
                    for(int j=loop.Count-1;j>=0&&loop.Count>3;j--)
                    {
                        V a=loop[(j+loop.Count-1)%loop.Count],b=loop[j],c=loop[(j+1)%loop.Count];
                        if((b-a).Dot(c-b)>0&&(b-a).Cross(c-a).Length<1e-10*(c-a).Length)loop.RemoveAt(j);
                    }
                    profile.Loops.Add(loop);
                }
                Finish(profile);
                // Revit rejects short lines. Collapse only sub-tolerance vertices,
                // selecting the endpoint with smaller swept area and bounding
                // cumulative change, including holes, to half a part per million.
                double budget=profile.Area*5e-7;
                foreach(var loop in profile.Loops)
                {
                    for(int j=loop.Count-1;j>=0&&loop.Count>3;j--)
                    {
                        int k=(j+1)%loop.Count;
                        V edge=loop[k]-loop[j];
                        if(edge.Length>accuracy/10)continue;
                        double left=edge.Cross(loop[j]-loop[(j+loop.Count-1)%loop.Count]).Length/2;
                        double right=edge.Cross(loop[(k+1)%loop.Count]-loop[k]).Length/2;
                        if(Math.Min(left,right)>budget)continue;
                        budget-=Math.Min(left,right);
                        loop.RemoveAt(left<right?j:k);
                    }
                }
                Finish(profile);
                profiles.Add(profile);
            }
            return profiles;
        }

        // A long thin triangle can have three long edges. Measure the distance
        // to every nonincident segment, also across trims and narrow returns.
        internal static double Clearance(Profile p)
        {
            double distance=p.MinEdge;
            foreach(var ring in p.Loops)
            for(int i=0;i<ring.Count;i++)
            foreach(var other in p.Loops)
            for(int j=0;j<other.Count;j++)
            {
                int k=(j+1)%other.Count;
                if(ring==other&&(i==j||i==k))continue;
                V u=ring[i]-other[j],e=other[k]-other[j];
                double t=Math.Max(0,Math.Min(1,u.Dot(e)/e.Dot(e)));
                distance=Math.Min(distance,(u-e*t).Length);
            }
            return distance;
        }

        internal static IEnumerable<Profile> Split(Profile p,double thickness,double accuracy)
        {
            if(p.Parts.Count<2)throw new InvalidOperationException("Нельзя разделить одиночный треугольник.");
            var vertices=p.Parts.SelectMany(t=>new[]{t.A,t.B,t.C}).ToList();
            bool byX=vertices.Max(v=>v.X)-vertices.Min(v=>v.X)>=vertices.Max(v=>v.Y)-vertices.Min(v=>v.Y);
            var order=Enumerable.Range(0,p.Parts.Count).OrderBy(i=>{
                var t=p.Parts[i];var center=t.A+t.B+t.C;
                return byX?center.X:center.Y;
            }).Select(i=>p.Indices[i]).ToList();
            int half=order.Count/2;
            return Merge(p.Registry,order.Take(half).ToList(),thickness,accuracy)
                .Concat(Merge(p.Registry,order.Skip(half).ToList(),thickness,accuracy));
        }

        internal static IEnumerable<Profile> Prepare(Profile p,double thickness,double accuracy,double shortEdge)
        {
            p.Gap=Clearance(p);
            p.Scale=1;
            while(p.Gap*p.Scale<shortEdge*2&&p.Scale<65536)p.Scale*=2;
            V start=p.Loops[0][0];
            double radius=p.Loops.SelectMany(loop=>loop).Max(v=>(v-start).Length)+p.Depth;
            // Keep scaled coordinates local and split before reaching design limits.
            if(p.Parts.Count>1&&(p.Gap*p.Scale<shortEdge*2||radius*p.Scale>16000))
            {
                foreach(var child in Split(p,thickness,accuracy))
                    foreach(var patch in Prepare(child,thickness,accuracy,shortEdge))yield return patch;
            }
            else yield return p;
        }

        private static void Finish(Profile p)
        {
            p.Area=0;
            var seed=p.Parts[0];
            p.BottomSample=(seed.A+seed.B+seed.C)*(1.0/3)-new V(0,0,p.Depth);
            p.MinEdge=double.MaxValue;
            foreach(var loop in p.Loops)
                for(int i=0;i<loop.Count;i++)
                {
                    V a=loop[i],b=loop[(i+1)%loop.Count];
                    p.MinEdge=Math.Min(p.MinEdge,(a-b).Length);
                    p.Area+=(a-seed.A).Cross(b-seed.A).Dot(p.Normal)/2;
                }
            double projected=p.Parts.Sum(t=>t.Area*Math.Abs(t.N.Z));
            if(!(p.Area>0)||Math.Abs(p.Area*Math.Abs(p.Normal.Z)-projected)>Math.Max(1e-10,projected*6e-7))
                throw new InvalidOperationException("Нарушена площадь профиля слоя при объединении контуров.");
        }
    }
}
