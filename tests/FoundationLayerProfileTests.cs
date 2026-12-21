using System;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.Productivity;

class FoundationLayerProfileTests
{
    static XYZ Point(double x, double y, double z = 0) => new XYZ(x / 304.8, y / 304.8, z / 304.8);
    static CurveLoop Profile(double gap, XYZ[] neighbours = null)
    {
        var edges = new Curve[] {
            Line.CreateBound(Point(0,0), Point(500,0)),
            Arc.Create(Point(500+gap,0), Point(500,500), Point(550,250)),
            Line.CreateBound(Point(500,500), Point(0,500)),
            Line.CreateBound(Point(0,500), Point(0,0,0.002))
        };
        return FoundationLayerProfile.Close(edges, Point(0,0), new XYZ(0,0,1), 0.8 / 304.8, neighbours);
    }
    static void Main()
    {
        var loop = Profile(0.004);
        if (!(loop[1] is Arc) || loop.Count != 4) throw new Exception("arc lost");
        for (int i = 0; i < loop.Count; i++)
            if (loop[i].GetEndPoint(1).DistanceTo(loop[(i+1)%loop.Count].GetEndPoint(0)) > 1e-10 ||
                loop[i].GetEndPoint(0).Z != 0) throw new Exception("open profile");
        var shared = Point(500,0);
        var repaired = Profile(0.127062, new[] { shared });
        if (repaired[0].GetEndPoint(1).DistanceTo(shared) > 1e-10 ||
            repaired[1].GetEndPoint(0).DistanceTo(shared) > 1e-10) throw new Exception("shared corner lost");
        var isolated = Profile(0.127062, new XYZ[0]);
        if (isolated[0].GetEndPoint(1).DistanceTo(isolated[1].GetEndPoint(0)) > 1e-10)
            throw new Exception("isolated gap left open");
        try { Profile(0.251, new XYZ[0]); throw new Exception("layer gap over limit"); }
        catch (InvalidOperationException) { }
        try { Profile(0.011); }
        catch (InvalidOperationException) { Console.WriteLine("PASS: arc, closing seam, plane and gap limit"); return; }
        throw new Exception("oversize gap accepted");
    }
}
