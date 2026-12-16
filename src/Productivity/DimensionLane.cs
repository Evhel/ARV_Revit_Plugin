using System;
namespace ARV.Productivity
{
    internal static class DimensionLane
    {
        internal static bool Conflicts(double from,double to,double station,double otherFrom,double otherTo,double otherStation,double gap,double tolerance)
        {return Math.Min(to,otherTo)-Math.Max(from,otherFrom)>tolerance&&Math.Abs(station-otherStation)<gap-tolerance;}
    }
}
