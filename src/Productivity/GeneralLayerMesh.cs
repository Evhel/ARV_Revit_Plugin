using System;
using System.Collections.Generic;
using System.Linq;

namespace ARV.Productivity
{
    // Pure geometry in internal feet. No model-specific IDs, contour sizes or pit rules.
    internal static class GeneralLayerMesh
    {
        internal struct V
        {
            internal double X, Y, Z;
            internal V(double x, double y, double z) { X=x; Y=y; Z=z; }
            public static V operator +(V a,V b)=>new V(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
            public static V operator -(V a,V b)=>new V(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
            public static V operator *(V a,double k)=>new V(a.X*k,a.Y*k,a.Z*k);
            internal double Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
            internal V Cross(V b)=>new V(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
            internal double Length=>Math.Sqrt(Dot(this));
            internal V Unit=>this*(1/Length);
        }
        internal sealed class Triangle
        {
            internal V A,B,C,N;
            internal double MinX,MaxX,MinY,MaxY;
            internal Triangle(V a,V b,V c)
            {
                A=a;B=b;C=c;N=(b-a).Cross(c-a).Unit;
                MinX=Math.Min(a.X,Math.Min(b.X,c.X));MaxX=Math.Max(a.X,Math.Max(b.X,c.X));
                MinY=Math.Min(a.Y,Math.Min(b.Y,c.Y));MaxY=Math.Max(a.Y,Math.Max(b.Y,c.Y));
            }
            internal double Z(double x,double y)=>A.Z-(N.X*(x-A.X)+N.Y*(y-A.Y))/N.Z;
            internal V Point(V p)=>new V(p.X,p.Y,Z(p.X,p.Y));
            internal double Area=>(B-A).Cross(C-A).Length/2;
        }
        internal sealed class Facet
        {
            internal int A,B,C;
            internal bool Paint;
            internal V Normal;
            internal Facet(int a,int b,int c,bool paint=false){A=a;B=b;C=c;Paint=paint;}
        }
        internal sealed class Shell
        {
            internal List<V> Vertices;
            internal List<Facet> Faces=new List<Facet>();
            internal double Volume,PaintArea;
        }
        internal sealed class Result
        {
            internal List<Shell> Shells=new List<Shell>();
            internal int InputTriangles,EnvelopeTriangles;
            internal double ProjectedArea,MaxThicknessError,MaxVertexMerge,OmittedArea;
        }
        private sealed class Registry
        {
            internal readonly List<V> Points=new List<V>();
            internal double MaxMove;
            private readonly Dictionary<string,List<int>> cells=new Dictionary<string,List<int>>();
            private readonly double size;
            internal Registry(double tolerance){size=tolerance;}
            private static string Key(long x,long y,long z)=>x+","+y+","+z;
            internal int Add(V p)
            {
                long x=(long)Math.Floor(p.X/size),y=(long)Math.Floor(p.Y/size),z=(long)Math.Floor(p.Z/size);
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++)
                {
                    List<int> found;
                    if(!cells.TryGetValue(Key(x+dx,y+dy,z+dz),out found))continue;
                    foreach(int i in found)if((Points[i]-p).Length<=size){MaxMove=Math.Max(MaxMove,(Points[i]-p).Length);return i;}
                }
                string key=Key(x,y,z);List<int> list;
                if(!cells.TryGetValue(key,out list))cells.Add(key,list=new List<int>());
                int result=Points.Count;Points.Add(p);list.Add(result);return result;
            }
        }
        private sealed class Edge
        {
            internal int A,B,Owner,Count=1,Other=-1;
            internal Edge(int a,int b,int owner){A=a;B=b;Owner=owner;}
        }
        private static string EdgeKey(int a,int b)=>Math.Min(a,b)+":"+Math.Max(a,b);
        private static double Cross(V a,V b,V p)=>(b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
        private static double Area2(IList<V> p)
        {
            if(p.Count<3)return 0;double area=0;
            for(int i=1;i<p.Count-1;i++)area+=Cross(p[0],p[i],p[i+1]);return area/2;
        }
        // Clip by an affine half-plane. Projected cells stay convex, so subtraction
        // creates disjoint convex fragments and needs no polygon/triangulation library.
        private static List<V> Clip(IList<V> polygon,Func<V,double> signed,bool inside,double epsilon)
        {
            var result=new List<V>();if(polygon.Count<3)return result;
            for(int i=0;i<polygon.Count;i++)
            {
                V a=polygon[i],b=polygon[(i+1)%polygon.Count];double da=signed(a),db=signed(b);
                bool ia=inside?da>=0:da<=0,ib=inside?db>=0:db<=0;
                if(ia)result.Add(a);
                if(ia!=ib)result.Add(a+(b-a)*(da/(da-db)));
            }
            for(int i=result.Count-1;i>=0&&result.Count>1;i--)
                if((result[i]-result[(i+1)%result.Count]).Length<=epsilon)result.RemoveAt(i);
            return result.Count>=3&&Math.Abs(Area2(result))>epsilon*epsilon?result:new List<V>();
        }
        private static IEnumerable<List<V>> Subtract(IList<V> polygon,IList<V> blocker,double epsilon)
        {
            var rest=polygon.ToList();double sign=Math.Sign(Area2(blocker));
            for(int i=0;i<blocker.Count&&rest.Count>=3;i++)
            {
                V a=blocker[i],b=blocker[(i+1)%blocker.Count];
                Func<V,double> side=p=>sign*Cross(a,b,p);
                var outside=Clip(rest,side,false,epsilon);if(outside.Count>=3)yield return outside;
                rest=Clip(rest,side,true,epsilon);
            }
        }
        internal static List<Triangle> Envelope(IList<Triangle> input,double epsilon,Action<string> progress=null)
        {
            var source=input.Where(t=>t.N.Z<-1e-8&&t.Area>epsilon*epsilon).ToList();
            if(source.Count==0)throw new InvalidOperationException("Не найдены нижние участки объёмных элементов.");
            if(source.Count>30000)throw new InvalidOperationException("Более 30000 нижних треугольников. Увеличьте допуск или уменьшите выбор.");
            var output=new List<Triangle>();
            var sorted=source.Select((t,i)=>Tuple.Create(t,i)).OrderBy(v=>v.Item1.MinX).ToList();
            for(int i=0;i<source.Count;i++)
            {
                if(i%100==0)progress?.Invoke("Нижняя огибающая: "+(i+1)+" / "+source.Count);
                var a=source[i];var cells=new List<List<V>>{new List<V>{a.A,a.B,a.C}};
                foreach(var candidate in sorted)
                {
                    var b=candidate.Item1;int j=candidate.Item2;
                    if(b.MinX>a.MaxX)break;
                    if(j==i||b.MaxX<a.MinX||b.MaxY<a.MinY||b.MinY>a.MaxY)continue;
                    // Equal coplanar sheets are owned once, by a stable input index.
                    bool same=new[]{a.A,a.B,a.C}.All(p=>Math.Abs(a.Z(p.X,p.Y)-b.Z(p.X,p.Y))<=epsilon);
                    if(same&&j>i)continue;
                    var block=new List<V>{b.A,b.B,b.C};
                    if(!same)block=Clip(block,p=>a.Z(p.X,p.Y)-b.Z(p.X,p.Y),true,epsilon);
                    if(block.Count<3)continue;
                    // A disjoint blocker must not split an unrelated cell merely
                    // because its infinite edge lines cross that cell.
                    V[] boundary={a.A,a.B,a.C};double winding=Math.Sign(Area2(boundary));
                    for(int edge=0;edge<3&&block.Count>=3;edge++)
                    {
                        V first=boundary[edge],last=boundary[(edge+1)%3];
                        block=Clip(block,p=>winding*Cross(first,last,p),true,epsilon);
                    }
                    if(block.Count<3)continue;
                    var next=new List<List<V>>();
                    foreach(var cell in cells)next.AddRange(Subtract(cell,block,epsilon));
                    cells=next;if(cells.Count==0)break;
                    if(cells.Count>100000)throw new InvalidOperationException("Слишком сложное разбиение нижней поверхности. Увеличьте допуск.");
                }
                foreach(var cell in cells)for(int k=1;k+1<cell.Count;k++)
                {
                    var triangle=new Triangle(a.Point(cell[0]),a.Point(cell[k]),a.Point(cell[k+1]));
                    if(triangle.Area>epsilon*epsilon){triangle.N=a.N;output.Add(triangle);}
                }
                if(output.Count>100000)throw new InvalidOperationException("Более 100000 участков нижней огибающей. Увеличьте допуск.");
            }
            return output;
        }
        internal static Result Build(IList<Triangle> input,double thickness,double accuracy,Action<string> progress=null)
        {
            if(!(thickness>0)||double.IsInfinity(thickness)||!(accuracy>0)||double.IsInfinity(accuracy))
                throw new ArgumentException("Толщина и допуск должны быть положительными конечными числами.");
            double epsilon=Math.Min(accuracy/100,thickness/10000);
            var envelope=Envelope(input,epsilon,progress);var registry=new Registry(epsilon);
            var coarse=new List<Facet>();
            foreach(var triangle in envelope)
            {
                int a=registry.Add(triangle.A),b=registry.Add(triangle.B),c=registry.Add(triangle.C);
                if(a!=b&&b!=c&&c!=a)
                {
                    V u=registry.Points[b]-registry.Points[a],v=registry.Points[c]-registry.Points[a];
                    if(u.Cross(v).Length>epsilon*2*Math.Max(u.Length,Math.Max(v.Length,(u-v).Length)))coarse.Add(new Facet(a,b,c){Normal=triangle.N});
                }
            }
            if(coarse.Count>15000||registry.Points.Count>20000)
                throw new InvalidOperationException("Слишком подробная нижняя огибающая. Увеличьте допуск или уменьшите выбор элементов.");
            // Split T-junctions before offsetting. This keeps both sides of every
            // shared edge identical even after clipping pits or crossing slopes.
            var triangles=new List<Facet>();int boundaryPoints=registry.Points.Count;
            foreach(var triangle in coarse)
            {
                int[] ids={triangle.A,triangle.B,triangle.C};var ring=new List<int>();
                for(int k=0;k<3;k++)
                {
                    V a=registry.Points[ids[k]],b=registry.Points[ids[(k+1)%3]],d=b-a;double squared=d.Dot(d);
                    var splits=new List<Tuple<double,int>>();
                    for(int i=0;i<boundaryPoints;i++)
                    {
                        V p=registry.Points[i];double t=(p-a).Dot(d)/squared;
                        if(t>=0&&t<1&&(p-(a+d*t)).Length<=epsilon)splits.Add(Tuple.Create(t,i));
                    }
                    ring.AddRange(splits.OrderBy(v=>v.Item1).Select(v=>v.Item2).Distinct());
                }
                ring = ring.Where((id,k)=>k==0||id!=ring[k-1]).ToList();
                if(ring.Count>1&&ring[0]==ring[ring.Count-1])ring.RemoveAt(ring.Count-1);
                if(ring.Count==3){triangles.Add(new Facet(ring[0],ring[1],ring[2]){Normal=triangle.Normal});continue;}
                V center=new V();foreach(int i in ring)center+=registry.Points[i];center=center*(1.0/ring.Count);
                int middle=registry.Add(center);
                for(int i=0;i<ring.Count;i++)if(ring[i]!=ring[(i+1)%ring.Count])triangles.Add(new Facet(middle,ring[i],ring[(i+1)%ring.Count]){Normal=triangle.Normal});
            }
            double omittedArea=0;
            triangles=triangles.Where(t=>
            {
                V u=registry.Points[t.B]-registry.Points[t.A],v=registry.Points[t.C]-registry.Points[t.A];
                V cross=u.Cross(v);double width=cross.Length/Math.Max(u.Length,Math.Max(v.Length,(u-v).Length));
                double error=Math.Abs(Math.Abs(cross.Unit.Z)*thickness/Math.Abs(t.Normal.Z)-thickness);
                bool keep=width>epsilon&&(error<=accuracy/4||width>accuracy/10);
                if(!keep)omittedArea+=cross.Length/2;
                return keep;
            }).GroupBy(t=>string.Join(":",new[]{t.A,t.B,t.C}.OrderBy(id=>id))).Select(g=>g.First()).ToList();
            var edges=new Dictionary<string,Edge>();
            for(int i=0;i<triangles.Count;i++)
            {
                var triangle=triangles[i];int[] ids={triangle.A,triangle.B,triangle.C};
                V normal=triangle.Normal;
                if(!(normal.Z<-1e-8))throw new InvalidOperationException("Нижняя огибающая содержит вырожденный участок.");
                for(int k=0;k<3;k++)
                {
                    int a=ids[k],b=ids[(k+1)%3];string key=EdgeKey(a,b);Edge edge;
                    if(edges.TryGetValue(key,out edge))
                    {if(edge.Count!=1||edge.A!=b||edge.B!=a)throw new InvalidOperationException("Не удалось сшить контур нижней огибающей при заданном допуске. Сохраните геометрию ошибки.");edge.Count++;edge.Other=i;}
                    else edges.Add(key,new Edge(a,b,i));
                }
            }
            omittedArea=Math.Abs(envelope.Sum(t=>t.Area)-triangles.Sum(t=>
                (registry.Points[t.B]-registry.Points[t.A]).Cross(registry.Points[t.C]-registry.Points[t.A]).Length/2));
            var result=new Result{InputTriangles=input.Count,EnvelopeTriangles=triangles.Count,MaxVertexMerge=registry.MaxMove,OmittedArea=omittedArea};
            // A vertical butt joint preserves the exact footprint and each patch's
            // normal thickness. Unlike a global mitre offset it cannot fold when a
            // tiny trimmed patch disappears. Different pitches may have a visible
            // vertical transition on the bottom; the UI states this explicitly.
            var shifts=triangles.Select(t=>thickness/Math.Abs(
                (registry.Points[t.B]-registry.Points[t.A]).Cross(registry.Points[t.C]-registry.Points[t.A]).Unit.Z)).ToList();
            if(shifts.Any(d=>double.IsNaN(d)||double.IsInfinity(d)||d>thickness*1000))
                throw new InvalidOperationException("Почти вертикальный нижний участок требует чрезмерной глубины слоя. Проверьте геометрию.");
            var bands=shifts.Select(d=>(long)Math.Round(d/(accuracy/10))).ToList();
            var neighbours=triangles.Select(t=>new List<int>()).ToList();
            foreach(var edge in edges.Values)if(edge.Count==2&&bands[edge.Owner]==bands[edge.Other])
            {neighbours[edge.Owner].Add(edge.Other);neighbours[edge.Other].Add(edge.Owner);}
            var groups=new Queue<HashSet<int>>();
            Action<HashSet<int>> enqueueConnected=subset=>
            {
                var pending=new HashSet<int>(subset);
                while(pending.Count>0)
                {
                    int seed=pending.Min();var part=new HashSet<int>{seed};var todo=new Queue<int>();todo.Enqueue(seed);pending.Remove(seed);
                    while(todo.Count>0)foreach(int next in neighbours[todo.Dequeue()])
                        if(pending.Remove(next)){part.Add(next);todo.Enqueue(next);}
                    groups.Enqueue(part);
                }
            };
            var visited=new HashSet<int>();
            for(int start=0;start<triangles.Count;start++)
            {
                if(!visited.Add(start))continue;
                var component=new HashSet<int>{start};var queue=new Queue<int>();queue.Enqueue(start);
                while(queue.Count>0)foreach(int next in neighbours[queue.Dequeue()])if(visited.Add(next)){component.Add(next);queue.Enqueue(next);}
                groups.Enqueue(component);
            }
            while(groups.Count>0)
            {
                var component=groups.Dequeue();
                double projectedArea=0;
                double shift=component.Average(i=>shifts[i]);
                var vertices=registry.Points.ToList();int count=vertices.Count;
                vertices.AddRange(registry.Points.Select(p=>p+new V(0,0,-shift)));
                var shell=new Shell{Vertices=vertices};
                foreach(int i in component)
                {
                    var t=triangles[i];V a=vertices[t.A],b=vertices[t.B],c=vertices[t.C];
                    V original=(b-a).Cross(c-a);
                    double error=Math.Abs(Math.Abs(original.Unit.Z)*shift-thickness);
                    result.MaxThicknessError=Math.Max(result.MaxThicknessError,error);
                    if(error>accuracy/2)throw new InvalidOperationException("Толщина участка вышла за заданный допуск.");
                    projectedArea+=Math.Abs(original.Z)/2;
                    shell.Faces.Add(new Facet(t.C,t.B,t.A));
                    shell.Faces.Add(new Facet(t.A+count,t.B+count,t.C+count,true));
                }
                foreach(var edge in edges.Values)
                {
                    bool first=component.Contains(edge.Owner),second=edge.Other>=0&&component.Contains(edge.Other);
                    if(first==second)continue;
                    int a=first?edge.A:edge.B,b=first?edge.B:edge.A;
                    shell.Faces.Add(new Facet(a,b,b+count));
                    shell.Faces.Add(new Facet(a,b+count,a+count));
                }
                var closed=new Dictionary<string,int>();
                var directions=new Dictionary<string,int>();
                foreach(var face in shell.Faces)
                {
                    int[] ids={face.A,face.B,face.C};
                    for(int i=0;i<3;i++){string key=EdgeKey(ids[i],ids[(i+1)%3]);int n;closed.TryGetValue(key,out n);closed[key]=n+1;int direction;directions.TryGetValue(key,out direction);directions[key]=direction+(ids[i]<ids[(i+1)%3]?1:-1);}
                    V a=vertices[face.A],b=vertices[face.B],c=vertices[face.C];
                    shell.Volume+=a.Dot(b.Cross(c))/6;
                    if(face.Paint)shell.PaintArea+=(b-a).Cross(c-a).Length/2;
                }
                if(closed.Values.Any(n=>n!=2)||directions.Values.Any(n=>n!=0)||!(shell.Volume>epsilon*epsilon*epsilon))
                {
                    // A point-touching hole is not a manifold solid. Partition the
                    // cells into separate closed bodies without discarding material.
                    if(component.Count==1)throw new InvalidOperationException("Не удалось замкнуть отдельный участок слоя.");
                    var ordered=component.OrderBy(i=>i).ToList();int middle=ordered.Count/2;
                    enqueueConnected(new HashSet<int>(ordered.Take(middle)));
                    enqueueConnected(new HashSet<int>(ordered.Skip(middle)));
                    continue;
                }
                result.ProjectedArea+=projectedArea;
                result.Shells.Add(shell);
            }
            return result;
        }
    }
}
