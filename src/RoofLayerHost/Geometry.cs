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
                    foreach(var p in curve.Tessellate().Concat(new[]{curve.Evaluate(.5,true)}))
                        using(var projected=face.Project(p))
                        {
                            if(projected==null)throw new InvalidOperationException("Не удалось проверить верх крыши.");
                            var n=face.ComputeNormal(projected.UVPoint);
                            output.Add(new TopPoint{Point=new XYZ(p.X,p.Y,p.Z),Normal=new XYZ(n.X,n.Y,n.Z)});
                        }
            if(output.Count==0)throw new InvalidOperationException("Не найдены верхние грани крыши.");
            return output;
        }
        internal static void CheckTop(IList<TopPoint> before,RoofBase roof)
        {
            var faces=Tops(roof);
            foreach(var p in before)
            {
                bool found=false;
                foreach(var face in faces)using(var projection=face.Project(p.Point))
                    if(projection!=null&&projection.Distance<1e-7&&face.ComputeNormal(projection.UVPoint).DotProduct(p.Normal)>1-1e-8){found=true;break;}
                if(!found)throw new InvalidOperationException("При временном изменении толщины сдвинулся верх крыши. Нужна крыша по граням с расположением граней «Верх». Исходная крыша восстановлена.");
            }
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
                for(int i=0;i<roofs.Count;i++)
                {
                    CheckTop(tops[i],roofs[i]);var current=SampleTops(roofs[i]);
                    foreach(var sample in current)
                    {
                        bool found=false;var point=sample.Point-anchor;
                        foreach(Face face in original.Faces)using(var projection=face.Project(point))
                            if(projection!=null&&projection.Distance<1e-7&&face.ComputeNormal(projection.UVPoint).DotProduct(sample.Normal)>1-1e-8){found=true;break;}
                        if(!found)throw new InvalidOperationException("Верх временного объёма вышел за пределы исходных поверхностей. Перенос отменён.");
                    }
                    solids.AddRange(Solids(roofs[i]));
                }
                if(solids.Count==0)throw new InvalidOperationException("Временная крыша не содержит объёма.");
                progress("Временная крыша до глубины "+(width*304.8).ToString("0.###")+" мм: копирование "+solids.Count+" тел без объединения");
                var output=new List<Solid>();
                try
                {
                    foreach(var solid in solids)output.Add(SolidUtils.CreateTransformed(solid,Transform.CreateTranslation(-anchor)));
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
