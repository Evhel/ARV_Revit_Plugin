using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    // Read-only export, invoked explicitly from the result dialog. Coordinates are project
    // internal feet. Capturing sources and the generated instance lets us separate source
    // defects, Boolean topology changes and placement problems without opening Revit remotely.
    internal static class WaterproofingDiagnostics
    {
        internal static void Save(string path, IEnumerable<Element> sources, Element result, Solid union = null, XYZ origin = null, string failure = null, IList<double[][]> layerTriangles = null, double? layerThicknessMm = null, double? layerAccuracyMm = null)
        {
            var capture = new GeometryCapture { PluginVersion = typeof(WaterproofingDiagnostics).Assembly.GetName().Version.ToString(), Format = "ARV.Waterproofing.Geometry.v1", Units = "feet", FeetToMillimetres = 304.8, Failure = failure };
            capture.LayerThicknessMm=layerThicknessMm;capture.LayerAccuracyMm=layerAccuracyMm;
            if(layerTriangles!=null&&layerTriangles.Count>0){capture.LayerTriangles=layerTriangles.ToList();capture.LayerTrianglesFrame="layer-local-feet";}
            foreach (var source in sources) Capture(source, "source", capture);
            if (result != null) Capture(result, "result", capture);
            if (union != null)
                using (var translated = SolidUtils.CreateTransformed(union, Transform.CreateTranslation(origin ?? XYZ.Zero)))
                    CaptureBody(translated, "union", "", "", 0, capture);
            using (var stream = File.Create(path))
                new DataContractJsonSerializer(typeof(GeometryCapture)).WriteObject(stream, capture);
        }

        private static void Capture(Element element, string role, GeometryCapture capture)
        {
            var solids = new List<Solid>();
            try
            {
                using (var options = new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false })
                    WaterproofingUnion.Collect(element.get_Geometry(options), Transform.Identity, solids, role == "result");
                for (int i = 0; i < solids.Count; i++)
                    CaptureBody(solids[i], role, element.Id.ToString(), element.Category?.Name ?? "", i, capture);
            }
            finally { foreach (var solid in solids) solid.Dispose(); }
        }
        private static void CaptureBody(Solid solid, string role, string elementId, string category, int index, GeometryCapture capture)
        {
            var data = new CapturedSolid { Role = role, ElementId = elementId,
                Category = category, Index = index, Volume = role == "result" ? 0 : solid.Volume };
            foreach (Face face in solid.Faces)
            {
                var faceData = new CapturedFace { Index = data.Faces.Count, Kind = face.GetType().Name, Area = face.Area };
                var plane = face as PlanarFace;
                if (plane != null) { faceData.Origin = Point(plane.Origin); faceData.Normal = Point(plane.FaceNormal); }
                foreach (var loop in face.GetEdgesAsCurveLoops())
                    faceData.EdgeLoops.Add(loop.Select(curve => new CapturedCurve {
                        Kind = curve.GetType().Name, Points = curve.Tessellate().Select(Point).ToArray()
                    }).ToArray());
                using (var mesh = face.Triangulate())
                    for (int triangleIndex = 0; triangleIndex < mesh.NumTriangles; triangleIndex++)
                    {
                        var triangle = mesh.get_Triangle(triangleIndex);
                        faceData.Triangles.Add(new[] { Point(triangle.get_Vertex(0)), Point(triangle.get_Vertex(1)), Point(triangle.get_Vertex(2)) });
                        if (plane == null)
                            CaptureNormal(face, (triangle.get_Vertex(0) + triangle.get_Vertex(1) + triangle.get_Vertex(2)) / 3.0, faceData);
                    }
                data.Faces.Add(faceData);
            }
            capture.Solids.Add(data);
        }
        private static void CaptureNormal(Face face, XYZ sample, CapturedFace data)
        {
            try
            {
                using (var projection = face.Project(sample))
                {
                    if (projection == null) { data.NormalSamplingError = "Проекция вне грани"; return; }
                    var normal = face.ComputeNormal(projection.UVPoint);
                    if (normal == null || new[] { normal.X, normal.Y, normal.Z }.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
                    { data.NormalSamplingError = "Некорректная нормаль"; return; }
                    data.NormalSamples.Add(new[] { Point(projection.XYZPoint), Point(normal) });
                }
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (Exception ex) { data.NormalSamplingError = ex.Message; }
        }
        private static double[] Point(XYZ point) => new[] { point.X, point.Y, point.Z };
    }
    [DataContract] internal sealed class GeometryCapture
    {
        [DataMember(EmitDefaultValue = false)] public string PluginVersion;
        [DataMember] public string Format;
        [DataMember(EmitDefaultValue = false)] public string Failure;
        [DataMember(EmitDefaultValue = false)] public List<double[][]> LayerTriangles;
        [DataMember(EmitDefaultValue = false)] public string LayerTrianglesFrame;
        [DataMember(EmitDefaultValue = false)] public double? LayerThicknessMm;
        [DataMember(EmitDefaultValue = false)] public double? LayerAccuracyMm;
        [DataMember] public string Units;
        [DataMember] public double FeetToMillimetres;
        [DataMember] public List<CapturedSolid> Solids = new List<CapturedSolid>();
    }
    [DataContract] internal sealed class CapturedSolid
    {
        [DataMember] public string Role;
        [DataMember] public string ElementId;
        [DataMember] public string Category;
        [DataMember] public int Index;
        [DataMember] public double Volume;
        [DataMember] public List<CapturedFace> Faces = new List<CapturedFace>();
    }
    [DataContract] internal sealed class CapturedFace
    {
        [DataMember] public int Index;
        [DataMember] public string Kind;
        [DataMember] public double Area;
        [DataMember] public double[] Origin;
        [DataMember] public List<double[][]> NormalSamples = new List<double[][]>();
        [DataMember(EmitDefaultValue = false)] public string NormalSamplingError;
        [DataMember] public double[] Normal;
        [DataMember] public List<CapturedCurve[]> EdgeLoops = new List<CapturedCurve[]>();
        [DataMember] public List<double[][]> Triangles = new List<double[][]>();
    }
    [DataContract] internal sealed class CapturedCurve
    {
        [DataMember] public string Kind;
        [DataMember] public double[][] Points;
    }
}
