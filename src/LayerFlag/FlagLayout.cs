using ARV.Common;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    internal static class FlagLayout
    {
        private static double Mm(double value) => UnitUtils.ConvertToInternalUnits(value, UnitTypeId.Millimeters);
        private static void Text(Element flag,string name,string value)
        {
            var p=FlagFamily.Parameter(flag,name,StorageType.String);
            if(p.AsString()!=value && !p.Set(value)) throw new InvalidOperationException("Не удалось записать «"+name+"» флажка.");
        }
        public static void Fill(Document doc,View view,FamilyInstance flag,PreparedFamily family,IList<LayerRow> rows,XYZ insertion)
        {
            Text(flag,"Layers Construction",string.Join("\r\n",rows.Select(r=>r.Name)));
            Text(flag,"Layers Thickness",string.Join("\r\n",rows.Select(r=>r.ThicknessCellText)));
            var count = FlagFamily.Parameter(flag,"Row Count",StorageType.Integer);
            if(count.AsInteger()!=rows.Count && !count.Set(rows.Count)) throw new InvalidOperationException("Семейство не приняло число строк.");
            double width=MeasureWidth(doc,view,insertion,family.Fonts,rows,family.CompactText);
            if(!FlagFamily.Parameter(flag,"Width",StorageType.Double).Set(width)) throw new InvalidOperationException("Не удалось установить ширину флажка по тексту.");
        }
        private static double MeasureWidth(Document doc,View view,XYZ point,IList<TextStyleInfo> fonts,IList<LayerRow> rows,bool compact)
        {
            double measured=0;
            using(var tx=new SubTransaction(doc))
            {
                tx.Start();
                var original=new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().OrderBy(t=>t.Id.GetIdValue()).FirstOrDefault();
                if(original==null) throw new InvalidOperationException("В проекте нет типа текста для измерения ширины флажка.");
                var type=(TextNoteType)original.Duplicate("ARV_Временный замер_"+Guid.NewGuid().ToString("N"));
                foreach(var font in fonts)
                {
                    Set(type,BuiltInParameter.TEXT_FONT,font.Font);Set(type,BuiltInParameter.TEXT_SIZE,font.Size);
                    Set(type,BuiltInParameter.TEXT_WIDTH_SCALE,FlagTextFormat.NormalWidthScale(font.WidthScale,compact));Set(type,BuiltInParameter.TEXT_STYLE_BOLD,font.Bold);Set(type,BuiltInParameter.TEXT_STYLE_ITALIC,font.Italic);
                    var notes = rows.Select(r => r.Name).Concat(rows.Select(r => r.ThicknessText)).Where(t => t.Length > 0).Distinct()
                        .ToDictionary(t => t, t => TextNote.Create(doc,view.Id,point,t,type.Id));
                    doc.Regenerate();
                    double nameWidth = rows.Max(r => notes[r.Name].Width);
                    double thicknessWidth = rows.Select(r => r.ThicknessText).Where(t => t.Length > 0).Select(t => notes[t].Width).DefaultIfEmpty(0).Max();
                    measured=Math.Max(measured,nameWidth+thicknessWidth);
                }
                // Временные тексты и тип откатываются; Width измеряется Revit в единицах бумаги.
                if(tx.RollBack()!=TransactionStatus.RolledBack) throw new InvalidOperationException("Не удалось удалить временные тексты измерения.");
            }
            return Mm(FlagTextFormat.Width(UnitUtils.ConvertFromInternalUnits(measured,UnitTypeId.Millimeters),compact));
        }
        private static void Set(Element type,BuiltInParameter id,string value){var p=type.get_Parameter(id);if(p!=null && !p.IsReadOnly)p.Set(value);}
        private static void Set(Element type,BuiltInParameter id,double value){var p=type.get_Parameter(id);if(p!=null && !p.IsReadOnly)p.Set(value);}
        private static void Set(Element type,BuiltInParameter id,int value){var p=type.get_Parameter(id);if(p!=null && !p.IsReadOnly)p.Set(value);}
        public static void Orient(Document doc,View view,FamilyInstance flag,XYZ insertion,FlagPlan plan)
        {
            double distance=insertion.DistanceTo(plan.Target);
            var length=FlagFamily.Parameter(flag,"L arrow",StorageType.Double);
            if(Math.Abs(length.AsDouble()-distance/view.Scale)>1e-10 && !length.Set(distance/view.Scale)) throw new InvalidOperationException("Не удалось задать длину стрелки.");
            FlagFamily.Parameter(flag,"Bend",StorageType.Integer,false)?.Set(0);
            FlagFamily.Parameter(flag,"Black line",StorageType.Integer,false)?.Set(0);
            Point2 wanted=Vector(view,plan.Direction).Unit;
            bool found=false;
            var diagnostics = new List<string> { "ARV LayerFlag " + typeof(FlagLayout).Assembly.GetName().Version, "Family: " + flag.Symbol.Family.Name, "Coordinates: projected model feet", "View scale: " + view.Scale,
                "Wanted: " + Coordinates(wanted), "Insertion: " + Coordinates(Vector(view, insertion)), "Target: " + Coordinates(Vector(view, plan.Target)) };
            diagnostics.Add("Width paper feet: " + FlagFamily.Parameter(flag,"Width",StorageType.Double).AsDouble().ToString("R",CultureInfo.InvariantCulture));
            diagnostics.Add("Shaft paper feet: " + length.AsDouble().ToString("R",CultureInfo.InvariantCulture));
            // Угол задаётся исправленными формулами семейства; для горизонтальной
            // стрелки сначала используем точное положение 90 у верхнего угла.
            var leaderPosition = FlagFamily.Parameter(flag,"Leader Position",StorageType.Integer,false);
            var positions = (Math.Abs(wanted.X) > 0.9 ? new[]{90,leaderPosition?.AsInteger() ?? 3,0,1,2,3} : new[]{leaderPosition?.AsInteger() ?? 3,0,1,2,3,90}).Distinct().ToArray();
            double recognitionTolerance = Math.Min(Mm(0.02)*view.Scale, distance/20);
            foreach(int right in new[]{wanted.X>0 ? 1:0,wanted.X>0 ? 0:1})
            {
                if(found)break;
                foreach(int position in positions)
                {
                    if(found) break;
                    using(var attempt=new SubTransaction(doc))
                    {
                        attempt.Start();
                        FlagFamily.Parameter(flag,"Right",StorageType.Integer,false)?.Set(right);
                        leaderPosition?.Set(position);
                        doc.Regenerate();
                        var lines=Lines(flag,view);
                        var shape=ArrowGeometry.FindForPlacement(lines,recognitionTolerance,wanted,length.AsDouble()*view.Scale);
                        var observed = shape ?? ArrowGeometry.FindForPlacement(lines, recognitionTolerance, null, length.AsDouble()*view.Scale);
                        diagnostics.Add("Side=" + right + "; position=" + position + "; segments=" + lines.Count + "; arrow=" + (observed == null ? "none" : Coordinates(observed.Direction)));
                        if (diagnostics.Count < 20) foreach (var segment in lines) diagnostics.Add("Line " + Coordinates(segment.A) + " -> " + Coordinates(segment.B));
                        if(shape!=null && ArrowGeometry.BodyBehind(lines,shape,Mm(0.5)*view.Scale))
                        { if(attempt.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Не удалось подтвердить положение стрелки.");found=true; }
                        else attempt.RollBack();
                    }
                }
            }
            if(!found) throw PlacementError(diagnostics);
            for(int pass=0;pass<3;pass++)
            {
                doc.Regenerate();
                var shape=ArrowGeometry.FindForPlacement(Lines(flag,view),recognitionTolerance,wanted,length.AsDouble()*view.Scale);
                if(shape==null) throw PlacementError(diagnostics);
                diagnostics.Add("Adjustment " + pass + "; tip=" + Coordinates(shape.Tip) + "; base=" + Coordinates(shape.Base) + "; length=" + shape.StemLength.ToString("R", CultureInfo.InvariantCulture));
                var basePoint=Point(view,shape.Base);
                XYZ shift=insertion-basePoint;
                ElementTransformUtils.MoveElement(doc,flag.Id,shift);
                double error=distance-shape.StemLength;
                if(Math.Abs(error)<=LayerGeometry.Tolerance && (Point(view,shape.Tip)+shift).DistanceTo(plan.Target)<=LayerGeometry.Tolerance) return;
                if(!length.Set(length.AsDouble()+error/view.Scale)) throw new InvalidOperationException("Не удалось подогнать длину стрелки к конструкции.");
            }
            doc.Regenerate();
            var finalShape=ArrowGeometry.FindForPlacement(Lines(flag,view),recognitionTolerance,wanted,length.AsDouble()*view.Scale);
            if(finalShape==null || Point(view,finalShape.Tip).DistanceTo(plan.Target)>LayerGeometry.Tolerance)
            {
                diagnostics.Add("Final arrow: " + (finalShape == null ? "none" : "tip=" + Coordinates(finalShape.Tip) + "; base=" + Coordinates(finalShape.Base)));
                throw PlacementError(diagnostics);
            }
        }
        private static string Coordinates(Point2 value) => value.X.ToString("R", CultureInfo.InvariantCulture) + "," + value.Y.ToString("R", CultureInfo.InvariantCulture);
        private static InvalidOperationException PlacementError(IList<string> diagnostics)
        {
            string message = "ARV не смог автоматически разместить стрелку. Создание флажка отменено. Менять семейство вручную не требуется.";
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ARV", "LayerFlag", "Diagnostics");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "Placement_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllLines(path, diagnostics);
                return new InvalidOperationException(message + "\nОтчёт об ошибке: " + path);
            }
            catch (IOException) { return new InvalidOperationException(message + "\nНе удалось сохранить отчёт об ошибке."); }
            catch (UnauthorizedAccessException) { return new InvalidOperationException(message + "\nНет доступа для сохранения отчёта об ошибке."); }
        }
        private static Point2 Vector(View view,XYZ value) => new Point2(value.DotProduct(view.RightDirection),value.DotProduct(view.UpDirection));
        private static XYZ Point(View view,Point2 value)
        {
            var origin=Vector(view,view.Origin);
            return view.Origin+view.RightDirection*(value.X-origin.X)+view.UpDirection*(value.Y-origin.Y);
        }
        private static List<Segment2> Lines(FamilyInstance flag, View view) => FlagGraphics.Lines(flag, view);
    }
}
