using System;
using System.Collections.Generic;
using System.Linq;
using V=ARV.Productivity.GeneralLayerMesh.V;

namespace ARV.Productivity
{
    // One vertex registry for the entire lower skin. Units are internal feet.
    internal sealed class MitredSkin
    {
        internal sealed class Edge
        {
            internal int A,B;
            internal V? Mid;
        }
        internal sealed class Patch
        {
            internal V N,Origin;
            internal List<List<Edge>> Rings=new List<List<Edge>>();
        }
        internal readonly List<Patch> Faces=new List<Patch>();
        internal readonly List<V> Top=new List<V>(),Bottom=new List<V>();
        internal readonly List<Edge> Boundary=new List<Edge>();
        internal double MaxCorrection;
        private readonly double tolerance;
        internal MitredSkin(double tolerance){this.tolerance=tolerance;}

        private int Id(V p)
        {
            int id=Top.FindIndex(q=>(q-p).Length<=Math.Min(tolerance,.01/304.8));
            if(id>=0)return id;
            Top.Add(p);return Top.Count-1;
        }

        internal void Add(V? normal,List<List<(V start,V? mid)>> rings)
        {
            var points=rings.SelectMany(r=>r.Select(e=>e.start)).ToList();
            V origin=points.Aggregate(new V(),(a,b)=>a+b)*(1.0/points.Count);
            V n=new V();
            foreach(var ring in rings)
                for(int i=0;i<ring.Count;i++)
                    n+=(ring[i].start-origin).Cross(ring[(i+1)%ring.Count].start-origin);
            n=normal??n.Unit;
            if(!(n.Z< -1e-8))throw new InvalidOperationException("Не определена плоскость нижнего ската.");
            var patch=new Patch{N=n,Origin=origin};
            foreach(var ring in rings)
            {
                var edges=new List<Edge>();
                for(int i=0;i<ring.Count;i++)
                {
                    int a=Id(ring[i].start),b=Id(ring[(i+1)%ring.Count].start);
                    if(a==b)continue;
                    V? mid=ring[i].mid;
                    if(mid.HasValue)
                    {
                        double dz=(mid.Value-origin).Dot(n);
                        if(Math.Abs(dz)>tolerance)throw new InvalidOperationException("Дуга вне допуска плоскости.");
                        mid=mid.Value-n*dz;
                    }
                    edges.Add(new Edge{A=a,B=b,Mid=mid});
                }
                if(edges.Count<2)throw new InvalidOperationException("Вырожденная граница нижней поверхности.");
                patch.Rings.Add(edges);
            }
            Faces.Add(patch);
        }

        // Join consecutive coplanar patches without introducing a seam in the body.
        private void Join()
        {
            for(int i=0;i<Faces.Count;i++)
            for(int j=i+1;j<Faces.Count;j++)
            {
                Patch a=Faces[i],b=Faces[j];
                if((a.N-b.N).Length>1e-9||Math.Abs((a.Origin-b.Origin).Dot(a.N))>1e-8)continue;
                var all=a.Rings.Concat(b.Rings).SelectMany(r=>r).ToList();
                var keep=all.Where(e=>!all.Any(f=>e.A==f.B&&e.B==f.A&&!e.Mid.HasValue&&!f.Mid.HasValue)).ToList();
                if(keep.Count==all.Count||keep.Count==0||keep.GroupBy(e=>e.A).Any(g=>g.Count()!=1))continue;
                var rings=new List<List<Edge>>();
                while(keep.Count>0)
                {
                    var loop=new List<Edge>();var edge=keep[0];
                    do
                    {
                        loop.Add(edge);keep.Remove(edge);
                        if(edge.B==loop[0].A)break;
                        edge=keep.Single(e=>e.A==edge.B);
                    }while(true);
                    rings.Add(loop);
                }
                a.Rings=rings;Faces.RemoveAt(j);j=i;
            }
        }

        private V Intersect(V p,List<Patch> planes,double offset)
        {
            // Orthogonalise constraints so a ridge retains its free direction.
            V q=p;
            var basis=new List<V>();
            foreach(var face in planes)
            {
                V axis=face.N;
                foreach(var u in basis)axis-=u*axis.Dot(u);
                if(axis.Length<1e-7||basis.Count==3)continue;
                var v=axis.Unit;
                q+=v*((offset-(q-face.Origin).Dot(face.N))/v.Dot(face.N));
                basis.Add(v);
            }
            if(planes.Any(f=>Math.Abs((q-f.Origin).Dot(f.N)-offset)>1e-8))
                throw new InvalidOperationException("Смещённые плоскости не образуют общую вершину.");
            return q;
        }

        // Signed area including openings and the circular segments between
        // arc chords and the true boundary. Independent of Revit triangulation.
        internal double Area(bool bottom)
        {
            double total=0;
            var pts=bottom?Bottom:Top;
            foreach(var patch in Faces)
            foreach(var edge in patch.Rings.SelectMany(r=>r))
            {
                V a=pts[edge.A],b=pts[edge.B];
                total+=(a-patch.Origin).Cross(b-patch.Origin).Dot(patch.N)/2;
                if(!edge.Mid.HasValue)continue;
                V mid=edge.Mid.Value;
                if(bottom)mid+=(a-Top[edge.A]+b-Top[edge.B])*.5;
                V u=mid-a,v=b-mid;
                double cross=u.Cross(v).Dot(patch.N);
                double angle=2*Math.Atan2(cross,u.Dot(v));
                if(Math.Abs(angle)<1e-8)continue;
                double radius=(b-a).Length/(2*Math.Sin(angle/2));
                total+=radius*radius*(angle-Math.Sin(angle))/2;
            }
            return total;
        }

        internal void Solve(double thickness,double shortEdge)
        {
            Join();
            var rings=Faces.SelectMany(f=>f.Rings).ToList();
            // Remove redundant straight subdivisions only on every incident ring together.
            for(int i=0;i<Top.Count;i++)
            {
                var incident=rings.Where(r=>r.Any(e=>e.A==i)).ToList();
                if(incident.Count==0||incident.Any(r=>r.Count<=3))continue;
                bool straight=true;
                foreach(var r in incident)
                {
                    Edge a=r.Single(e=>e.B==i),b=r.Single(e=>e.A==i);
                    V u=Top[i]-Top[a.A],v=Top[b.B]-Top[i];
                    if(a.Mid.HasValue||b.Mid.HasValue||u.Dot(v)<=0||
                       u.Cross(v).Length>Math.Min(tolerance,1e-6)*(u+v).Length)straight=false;
                }
                if(!straight)continue;
                foreach(var r in incident)
                {
                    var b=r.Single(e=>e.A==i);r.Single(e=>e.B==i).B=b.B;r.Remove(b);
                }
            }
            for(int i=0;i<Top.Count;i++)
            {
                var planes=Faces.Where(f=>f.Rings.Any(r=>r.Any(e=>e.A==i))).ToList();
                var q=Intersect(Top[i],planes,0);
                MaxCorrection=Math.Max(MaxCorrection,(q-Top[i]).Length);
                if(MaxCorrection>tolerance)throw new InvalidOperationException("Упрощение ската превышает заданный допуск.");
                Top[i]=q;Bottom.Add(Intersect(q,planes,thickness));
            }
            foreach(var group in rings.SelectMany(r=>r).GroupBy(e=>(Math.Min(e.A,e.B),Math.Max(e.A,e.B))))
            {
                var e=group.First();
                if(group.Count()==1)Boundary.Add(e);
                else if(group.Count()!=2||group.Last().B!=e.A)
                    throw new InvalidOperationException("Нарушена ориентация общего ребра скатов.");
                V upper=Top[e.B]-Top[e.A],lower=Bottom[e.B]-Bottom[e.A];
                if(upper.Length<=shortEdge||lower.Length<=shortEdge||upper.Dot(lower)<=0)
                    throw new InvalidOperationException("При этой толщине исчезает ребро сопряжения.");
            }
        }
    }
}
