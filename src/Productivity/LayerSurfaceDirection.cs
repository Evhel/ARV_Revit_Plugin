using System;
using V=ARV.Productivity.GeneralLayerMesh.V;
using T=ARV.Productivity.GeneralLayerMesh.Triangle;
namespace ARV.Productivity
{
    internal static class LayerSurfaceDirection
    {
        // Same angular classification used by the existing waterproofing tool.
        // Non-planar side walls can have tiny negative native normal Z values.
        // They are not lower surfaces and must not enter the vertical-depth solver.
        internal static bool IsLower(double nativeNormalZ,bool planar)
        {
            if(double.IsNaN(nativeNormalZ)||double.IsInfinity(nativeNormalZ))
                throw new ArgumentException("Не определена нормаль исходной поверхности.");
            double tolerance=planar?1e-8:Math.Sin(0.1*Math.PI/180.0);
            return nativeNormalZ < -tolerance;
        }
        internal static T OnNativePlane(T triangle,V normal,V origin,double maximumMove)
        {
            if(!(normal.Z < -1e-8))throw new InvalidOperationException("Не определена опорная плоскость нижней поверхности.");
            Func<V,V> project=p=>new V(p.X,p.Y,origin.Z-(normal.X*(p.X-origin.X)+normal.Y*(p.Y-origin.Y))/normal.Z);
            V a=project(triangle.A),b=project(triangle.B),c=project(triangle.C);
            if((a-triangle.A).Length>maximumMove||(b-triangle.B).Length>maximumMove||(c-triangle.C).Length>maximumMove)
                throw new InvalidOperationException("Расчётный фрагмент сетки не согласуется с исходной поверхностью в пределах допуска. Сохраните геометрию ошибки.");
            var stable=new T(a,b,c);
            if(stable.N.Dot(normal)<0)stable=new T(a,c,b);
            stable.N=normal;
            return stable;
        }

    }
}
