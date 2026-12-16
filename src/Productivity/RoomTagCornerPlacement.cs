using System;
using System.Collections.Generic;
using System.Linq;
namespace ARV.Productivity
{
    internal sealed class RoomTagPoint
    {internal double X,Y;internal RoomTagPoint(double x,double y){X=x;Y=y;}}
    internal static class RoomTagCornerPlacement
    {
        internal static RoomTagPoint Choose(IEnumerable<RoomTagPoint> boundary,double horizontal,double vertical,bool right,bool top,Func<double,double,bool> inside)
        {
            var vertices=boundary.ToList();if(vertices.Count==0)throw new InvalidOperationException("У помещения нет границы.");
            double x=right?vertices.Max(p=>p.X):vertices.Min(p=>p.X),y=top?vertices.Max(p=>p.Y):vertices.Min(p=>p.Y);
            // Always offset inward from the requested corner; another corner's offset is not equivalent.
            var candidates=vertices.Select(p=>new RoomTagPoint(p.X+(right?-horizontal:horizontal),p.Y+(top?-vertical:vertical)))
                .Where(p=>inside(p.X,p.Y)).OrderBy(p=>(p.X-x)*(p.X-x)+(p.Y-y)*(p.Y-y)).ThenBy(p=>p.X).ToList();
            if(candidates.Count==0)throw new InvalidOperationException("Помещение слишком узкое для заданных отступов.");
            return candidates[0];
        }
    }
}
