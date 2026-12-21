using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.RoofLayerHost
{
    internal static class Geometry
    {
        private sealed class RollbackErrors:IFailuresPreprocessor
        {
            internal readonly List<string> Errors=new List<string>();
            public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
            {
                foreach(var failure in accessor.GetFailureMessages())
                    if(failure.GetSeverity()!=FailureSeverity.Warning&&failure.GetSeverity()!=FailureSeverity.None)
                        Errors.Add(failure.GetDescriptionText());
                // Warnings retain Revit's normal handling. Errors are reported to the caller.
                return Errors.Count>0?FailureProcessingResult.ProceedWithRollBack:FailureProcessingResult.Continue;
            }
        }
        internal static void Commit(Transaction tx)
        {
            var handler=new RollbackErrors();
            var options=tx.GetFailureHandlingOptions().SetFailuresPreprocessor(handler).SetClearAfterRollback(true);
            tx.SetFailureHandlingOptions(options);
            if(tx.Commit()!=TransactionStatus.Committed)
                throw new InvalidOperationException("Revit отменил транзакцию. "+string.Join("; ",handler.Errors));
        }
        internal static void Collect(GeometryElement geometry,Transform transform,IList<Solid> output)
        {
            if(geometry==null)return;
            foreach(var obj in geometry)
            {
                var instance=obj as GeometryInstance;
                if(instance!=null)Collect(instance.GetSymbolGeometry(),transform.Multiply(instance.Transform),output);
                var solid=obj as Solid;
                if(solid!=null&&solid.Volume>1e-9)output.Add(SolidUtils.CreateTransformed(solid,transform));
            }
        }
        internal static List<Solid> Solids(Element element)
        {
            var solids=new List<Solid>();
            try{using(var opt=new Options{DetailLevel=ViewDetailLevel.Fine})Collect(element.get_Geometry(opt),Transform.Identity,solids);return solids;}
            catch{foreach(var s in solids)s.Dispose();throw;}
        }
        internal static Solid Union(IEnumerable<Solid> input,XYZ anchor)
        {
            Solid result=null;
            try
            {
                foreach(var solid in input)
                    using(var moved=SolidUtils.CreateTransformed(solid,Transform.CreateTranslation(-anchor)))
                    {
                        if(result==null)result=SolidUtils.CreateTransformed(moved,Transform.Identity);
                        else{var next=BooleanOperationsUtils.ExecuteBooleanOperation(result,moved,BooleanOperationsType.Union);result.Dispose();result=next;}
                    }
                if(result==null)throw new InvalidOperationException("В крыше нет замкнутого объёма.");
                var output=result;result=null;return output;
            }
            finally{result?.Dispose();}
        }
        internal sealed class TopPoint{internal XYZ Point,Normal;}
        internal static IList<Face> Tops(RoofBase roof)=>HostObjectUtils.GetTopFaces(roof).Select(r=>roof.GetGeometryObjectFromReference(r) as Face).Where(f=>f!=null).ToList();
        internal static List<TopPoint> SampleTops(RoofBase roof)
        {
            var output=new List<TopPoint>();
            foreach(var face in Tops(roof))
                foreach(var loop in face.GetEdgesAsCurveLoops())foreach(var curve in loop)
                    foreach(var p in Enumerable.Range(0, 5).Select(i => curve.IsBound
                        ? curve.Evaluate(i / 4.0, true)
                        : curve.Evaluate(curve.Period * i / 5.0, false)))
                    {
                        UV uv;
                        double distance;
                        ProjectOnSurface(face, p, out uv, out distance);
                        if(uv==null||distance>TopTolerance)throw new InvalidOperationException("Не удалось проверить верх крыши.");
                        var n=face.ComputeNormal(uv);
                        output.Add(new TopPoint{Point=new XYZ(p.X,p.Y,p.Z),Normal=new XYZ(n.X,n.Y,n.Z)});
                    }
            if(output.Count==0)throw new InvalidOperationException("Не найдены верхние грани крыши.");
            return output;
        }
        private const double TopTolerance = 0.001 / 304.8;

        private static void ProjectOnSurface(Face face, XYZ point, out UV uv, out double distance)
        {
            using (var hit = face.Project(point))
            {
                if (hit != null && hit.Distance <= TopTolerance)
                {
                    uv = hit.UVPoint;
                    distance = hit.Distance;
                    return;
                }
            }
            // A miter can change the trimmed edge when thickness changes. Compare
            // the supporting surfaces, then test the resulting solids separately.
            using (var surface = face.GetSurface()) surface.Project(point, out uv, out distance);
        }

        private static bool OnTop(TopPoint sample, IEnumerable<Face> faces, XYZ shift)
        {
            var point = sample.Point + shift;
            foreach (var face in faces)
            {
                var plane = face as PlanarFace;
                if (plane != null)
                {
                    if (Math.Abs((point - plane.Origin).DotProduct(plane.FaceNormal)) <= TopTolerance &&
                        plane.FaceNormal.DotProduct(sample.Normal) > 1 - 1e-8) return true;
                    continue;
                }
                UV uv;
                double distance;
                try { ProjectOnSurface(face, point, out uv, out distance); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { continue; }
                if (uv != null && Math.Abs(distance) <= TopTolerance &&
                    face.ComputeNormal(uv).DotProduct(sample.Normal) > 1 - 1e-8) return true;
            }
            return false;
        }

        private static bool AlignTop(Document doc, RoofBase roof, IList<TopPoint> original)
        {
            var faces = Tops(roof);
            if (original.All(point => OnTop(point, faces, XYZ.Zero))) return true;
            var offset = roof.get_Parameter(BuiltInParameter.ROOF_LEVEL_OFFSET_PARAM);
            if (offset == null || offset.IsReadOnly || offset.StorageType != StorageType.Double) return false;

            var first = original[0];
            // Some roofs rebuild with an elevation change. A temporary offset is
            // justified only if a single vertical translation matches every sample.
            var differences = faces.OfType<PlanarFace>()
                .Where(face => face.FaceNormal.Z > 1e-6 && face.FaceNormal.DotProduct(first.Normal) > 1 - 1e-8)
                .Select(face => (first.Point - face.Origin).DotProduct(face.FaceNormal) / face.FaceNormal.Z)
                .OrderBy(delta => Math.Abs(delta));
            foreach (double delta in differences)
            {
                if (!original.All(point => OnTop(point, faces, -XYZ.BasisZ * delta))) continue;
                if (!offset.Set(offset.AsDouble() + delta)) return false;
                doc.Regenerate();
                var rebuilt = Tops(roof);
                return original.All(point => OnTop(point, rebuilt, XYZ.Zero));
            }
            return false;
        }

        internal static List<Solid> PrefixParts(Document doc,IList<RoofBase> roofs,RoofType originalType,double width,ElementId material,XYZ anchor,IList<List<TopPoint>> tops,Solid original,Action<string> progress)
        {
            progress("Временная крыша до глубины "+(width*304.8).ToString("0.###")+" мм: перестроение");
            var type=(RoofType)originalType.Duplicate("ARV_TMP_"+Guid.NewGuid().ToString("N"));
            using(var cs=CompoundStructure.CreateSimpleCompoundStructure(new List<CompoundStructureLayer>{new CompoundStructureLayer(width,MaterialFunctionAssignment.Structure,material)}))type.SetCompoundStructure(cs);
            for(int i=0;i<roofs.Count;i++)
            {
                var id=roofs[i].ChangeTypeId(type.Id);
                if(id!=ElementId.InvalidElementId)roofs[i]=(RoofBase)doc.GetElement(id);
            }
            doc.Regenerate();var solids=new List<Solid>();
            try
            {
                progress("Временная крыша до глубины "+(width*304.8).ToString("0.###")+" мм: проверка верха");
                var originalFaces = original.Faces.Cast<Face>().ToList();
                for(int i=0;i<roofs.Count;i++)
                {
                    if (!AlignTop(doc, roofs[i], tops[i]) ||
                        SampleTops(roofs[i]).Any(sample => !OnTop(sample, originalFaces, -anchor)))
                        throw new InvalidOperationException("После изменения толщины Revit изменил положение верхних поверхностей крыши. " +
                            "ID крыши: " + roofs[i].Id + ". Выделение слоя остановлено, временные изменения отменяются.");
                    solids.AddRange(Solids(roofs[i]));
                }
                if(solids.Count==0)throw new InvalidOperationException("Временная крыша не содержит объёма.");
                progress("Временная крыша до глубины "+(width*304.8).ToString("0.###")+" мм: копирование "+solids.Count+" тел без объединения");
                var output=new List<Solid>();
                try
                {
                    foreach(var solid in solids)output.Add(SolidUtils.CreateTransformed(solid,Transform.CreateTranslation(-anchor)));
                    SolidValidation.Contains(original, output);
                    return output;
                }
                catch{foreach(var solid in output)solid.Dispose();throw;}
            }
            finally{foreach(var s in solids)s.Dispose();}
        }
        internal static Solid MaterialBody(Solid source,ElementId material)
        {
            using(var b=new BRepBuilder(BRepType.Solid))
            {
                var edges=new Dictionary<string,Tuple<BRepBuilderGeometryId,bool>>();
                foreach(Face face in source.Faces)
                {
                    var fid=b.AddFace(BRepBuilderSurfaceGeometry.Create(face.GetSurface(),null),!face.OrientationMatchesSurfaceOrientation);
                    b.SetFaceMaterialId(fid,material);
                    foreach(EdgeArray loop in face.EdgeLoops)
                    {
                        var lid=b.AddLoop(fid);
                        foreach(Edge edge in loop)
                        {
                            var c=edge.AsCurve();var points=c.Tessellate().Select(p=>string.Join(",",new[]{p.X,p.Y,p.Z}.Select(v=>Math.Round(v,9).ToString("F9",CultureInfo.InvariantCulture))));
                            string forward=string.Join(";",points),reverse=string.Join(";",points.Reverse());bool flipped=string.CompareOrdinal(forward,reverse)>0;
                            string key=c.GetType().FullName+":"+(flipped?reverse:forward);Tuple<BRepBuilderGeometryId,bool> item;
                            if(!edges.TryGetValue(key,out item)){item=Tuple.Create(b.AddEdge(BRepBuilderEdgeGeometry.Create(c)),flipped);edges.Add(key,item);}
                            b.AddCoEdge(lid,item.Item1,edge.IsFlippedOnFace(face)^(flipped!=item.Item2));
                        }
                        b.FinishLoop(lid);
                    }
                    b.FinishFace(fid);
                }
                if(b.Finish()!=BRepBuilderOutcome.Success||!b.IsResultAvailable())throw new InvalidOperationException("Не удалось перенести замкнутый объём слоя в семейство.");
                var result=b.GetResult();
                if(Math.Abs(result.Volume-source.Volume)>Math.Max(1e-7,source.Volume*1e-6)){result.Dispose();throw new InvalidOperationException("При переносе изменился объём слоя.");}
                return result;
            }
        }
    }
}
