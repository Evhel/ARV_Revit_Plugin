using System;
using System.Collections.Generic;
using System.Linq;
namespace ARV.Productivity
{
    internal sealed class PlanEdge
    {internal double X1,Y1,X2,Y2;internal PlanEdge(double x1,double y1,double x2,double y2){X1=x1;Y1=y1;X2=x2;Y2=y2;}}
    internal static class MasonryPlanIntervals
    {
        // Even/odd crossings preserve concave outlines and interior holes. X is dimension direction.
        internal static List<double[]> At(IEnumerable<PlanEdge> edges,double station)
        {
            var hits=edges.Where(e=>(e.Y1<=station&&e.Y2>station)||(e.Y2<=station&&e.Y1>station))
                .Select(e=>e.X1+(station-e.Y1)*(e.X2-e.X1)/(e.Y2-e.Y1)).OrderBy(x=>x).ToList();
            var result=new List<double[]>();
            if(hits.Count%2!=0)return result;
            for(int i=0;i+1<hits.Count;i+=2)if(hits[i+1]-hits[i]>1e-8)result.Add(new[]{hits[i],hits[i+1]});
            return result;
        }
    }
}
