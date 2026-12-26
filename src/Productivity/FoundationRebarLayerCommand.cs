extern alias ConcreteLayer;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;
using RebarLayerFamily = ConcreteLayer::ARV.RoofLayerHost.RebarLayerFamily;

namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed class FoundationRebarLayerCommand : ToolCommand
    {
        private const string Caption = "Слой под ФП";

        protected override Result Run()
        {
            var sources = Selected(WaterproofingUnion.CanSelect,
                "Выберите объёмный элемент, готовый слой или несколько элементов, затем нажмите «Готово».");
            if (sources.Count == 0) return Result.Cancelled;

            var materials = Types<Material>(Doc);
            if (materials.Count == 0)
            {
                Report(Caption, "В проекте нет материалов для нового слоя.");
                return Result.Cancelled;
            }
            var options = new ToolWindow(Caption, "Слой строится под выбранными элементами. Толщина измеряется перпендикулярно каждой нижней грани.");
            options.Note(sources.Count == 1 ? "Основа: " + sources[0].Name + " (ID " + sources[0].Id + ")" :
                "Выбрано элементов: " + sources.Count);
            options.Height = 640;
            options.RunButton.Content = "Создать слой";
            var layerInput = options.Text("Имя слоя", "");
            var thicknessInput = options.Text("Толщина по нормали, мм", "100");
            var materialInput = options.Choice("Материал объем", materials);
            materialInput.SelectedIndex = -1;
            var paintInput = options.Choice("Материал краска", materials);
            paintInput.SelectedIndex = -1;
            options.Note("Краска наносится на всю нижнюю поверхность слоя. Имя: Подготовка_Слой_Имя слоя_Толщина.");
            var mode=options.Choice("Построение",new[]{new Pick(1,"Единое тело с сопряжением скосов"),
                new Pick(2,"Сегменты с вертикальными стыками (1.35.16)"),new Pick(3,"Точный плоский режим")},1);
            var accuracyInput=options.Text("Допуск упрощения, мм","0.1");
            mode.SelectionChanged+=(sender,args)=>accuracyInput.IsEnabled=mode.SelectedIndex!=2;
            options.Note("В едином теле скосы соединяются по пересечению смещённых плоскостей. Допуск ограничивает выравнивание почти плоских участков.");
            bool mitred=false;
            double accuracy = 0;
            bool general = false;
            double thickness = 0;
            Material material = null;
            Material paint = null;
            string baseName = null;
            options.Validate = () =>
            {
                double minimum = App.Application.ShortCurveTolerance * 304.8;
                thickness = ToolWindow.Number(thicknessInput, "Толщина", minimum);
                mitred=mode.SelectedIndex==0;
                general=mode.SelectedIndex==1;
                accuracy = general||mitred ? ToolWindow.Number(accuracyInput, "Допуск", 0.01, Math.Min(5, thickness / 10)) : 0;
                baseName = FoundationLayerName.Create(layerInput.Text, thickness);
                material = (Material)Doc.GetElement(ElementIds.Create(ToolWindow.Id(materialInput)));
                paint = (Material)Doc.GetElement(ElementIds.Create(ToolWindow.Id(paintInput)));
            };
            if (!options.Show(Owner)) return Result.Cancelled;

            string revision = SourceSignature(sources);
            var tag = "ARV_FoundationLayer|normal-mm=" + thickness.ToString("R", CultureInfo.InvariantCulture) +
                "|geometry=" + (mitred ? "mitre-v1-"+accuracy.ToString("R",CultureInfo.InvariantCulture) : general ? "profiles-v4-" + accuracy.ToString("R", CultureInfo.InvariantCulture) : "planar-v1") + "|material=" + material.UniqueId + "|revision=" + revision + "|paint-v1=" + paint.UniqueId + "|name=" + baseName + "|sources=" +
                string.Join(";", sources.Select(element => element.UniqueId).Distinct().OrderBy(id => id, StringComparer.Ordinal));
            const string viewName = "под ФП";
            var existing = new FilteredElementCollector(Doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                .FirstOrDefault(instance => instance.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() == tag);
            if (existing != null)
            {
                TaskDialog.Show(Caption, "Для этого выбора, имени, толщины и материалов слой уже существует.\n\n" +
                    RebarLayerFamily.Show(Ui, existing, viewName));
                return Result.Succeeded;
            }

            var familyNames = new FilteredElementCollector(Doc).OfClass(typeof(Family)).Cast<Family>()
                .Select(family => family.Name);
            string familyName = FoundationLayerName.Available(baseName, familyNames);
            string template = RebarLayerFamily.FindTemplate(App);
            if (template == null) return Result.Cancelled;
            var bodies = new List<Solid>();
            var paintSamples = new List<Tuple<XYZ, XYZ>>();
            var capturedInput = new List<double[][]>();
            GeneralLayerMesh.Result generalResult = null;
            string folder = Path.Combine(Path.GetTempPath(), "ARV-FoundationLayer-" + Guid.NewGuid().ToString("N"));
            string stage = "Чтение геометрии выбранных элементов";
            Document familyDoc = null;
            WaterproofingUnion input=null;
            MitredLayer joined=null;
            try
            {
                XYZ anchor;
                double shortEdge = App.Application.ShortCurveTolerance;
                var previous = sources.Count == 1 ? sources[0] as FamilyInstance : null;
                if (previous != null) stage = "Построение по нижним граням семейства " + previous.Id;
                if(mitred)
                {
                    stage="Объединение исходных тел";
                    input=WaterproofingUnion.Build(sources,Warnings);
                    if(Warnings.Count!=0)throw new InvalidOperationException(string.Join("\n",Warnings));
                    anchor=input.Origin;
                    stage="Сопряжение нижних граней объединённого тела";
                    joined=new MitredLayer(input.Body,Feet(thickness),Feet(accuracy),shortEdge);
                    joined.Build(bodies,paintSamples,note=>stage=note);
                }
                else if (general)
                {
                    stage = "Общий расчёт нижней огибающей";
                    generalResult = GeneralLayerGeometry.Build(sources, Feet(thickness), Feet(accuracy), bodies, paintSamples, out anchor, note => stage = note, capturedInput);
                }
                else if (previous != null && FoundationLayerGeometry.TryBuildBelowLayer(previous, Feet(thickness), shortEdge, bodies))
                    anchor = previous.GetTransform().Origin;
                else using (var foundation = WaterproofingUnion.Build(sources, Warnings))
                {
                    anchor = foundation.Origin;
                    if (Warnings.Count != 0) throw new InvalidOperationException(string.Join("\n", Warnings));
                    stage = "Построение нижней оболочки";
                    string endReport;
                    using (var shell = WaterproofingLowerShell.Build(foundation.Body, App.Application.ShortCurveTolerance, out endReport, alignEnds: false))
                    {
                        stage = "Создание объёмного слоя под нижними гранями";
                        FoundationLayerGeometry.Build(shell, Feet(thickness), App.Application.ShortCurveTolerance, bodies);
                    }
                }
                var level = new FilteredElementCollector(Doc).OfClass(typeof(Level)).Cast<Level>()
                    .OrderBy(item => Math.Abs(item.ProjectElevation - anchor.Z)).FirstOrDefault();
                if (level == null) throw new InvalidOperationException("В проекте нет уровня для размещения слоя.");
                stage = "Создание семейства основы арматуры";
                familyDoc = App.Application.NewFamilyDocument(template);
                RebarLayerFamily.Build(Doc, familyDoc, material, bodies, note => stage = note, nativeBlend: true, paintMaterial: paint, typeName: familyName, layerThickness: Feet(thickness),
                    paintSamples: general||mitred ? paintSamples : null, expectedPaintArea: joined?.PaintArea ?? generalResult?.Shells.Sum(shell => shell.PaintArea) ?? 0,
                    paintSampleTolerance: general ? Feet(accuracy / 10) : 1e-6);
                Directory.CreateDirectory(folder);
                familyDoc.SaveAs(Path.Combine(folder, familyName + ".rfa"), new SaveAsOptions());
                stage = "Загрузка основы арматуры";
                var id = RebarLayerFamily.Load(Doc, familyDoc, level, anchor, tag, bodies, note => stage = note);
                string calculation = generalResult == null ? "" :
                    "\nОбщий режим: расчётный допуск " + accuracy.ToString("0.###") + " мм; вертикальные стыки разных уклонов." +
                    "\nНижних участков: " + generalResult.EnvelopeTriangles + "; замкнутых тел: " + bodies.Count + "." +
                    "\nМаксимальная расчётная ошибка нормальной толщины: " + (generalResult.MaxThicknessError * 304.8).ToString("0.######") + " мм." +
                    "\nИзменение площади при сшивке микрофрагментов: " + (generalResult.OmittedArea * 0.3048 * 0.3048).ToString("0.#########") + " м². Допуск тесселяции Revit применяется приближённо.";
                if(joined!=null)
                    calculation="\nСопряжённых участков: "+joined.Count+". Правка вершин до "+(joined.Correction*304.8).ToString("0.######")+" мм."+
                        MaterialReport(Doc.GetElement(id),material,paint,bodies.Sum(s=>s.Volume),joined.PaintArea);
                if(generalResult!=null)
                    calculation+=MaterialReport(Doc.GetElement(id),material,paint,bodies.Sum(s=>s.Volume),generalResult.Shells.Sum(s=>s.PaintArea));
                string display = RebarLayerFamily.Show(Ui, (FamilyInstance)Doc.GetElement(id), viewName);
                TaskDialog.Show(Caption, "Создан слой " + thickness.ToString("0.###") + " мм по нормали. Материал: " +
                    material.Name + ". Краска нижней поверхности: " + paint.Name + ".\nСемейство и тип: " + familyName + ". Revit подтвердил, что слой подходит как основа арматуры." + calculation + "\n\n" + display +
                    "\n\nДля следующего слоя выберите созданный элемент и повторите команду. При изменении основы слои автоматически не обновляются.");
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                ShowFailure(sources, stage + ". " + ex.Message, capturedInput, thickness, general||mitred ? (double?)accuracy : null,input);
                return Result.Cancelled;
            }
            finally
            {
                try { familyDoc?.Close(false); }
                finally
                {
                    input?.Dispose();
                    foreach (var body in bodies) body.Dispose();
                    try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
        private static string MaterialReport(Element instance,Material material,Material paint,double volume,double area)
        {
            string summary="\nРасчёт слоя: "+(volume*Math.Pow(.3048,3)).ToString("0.######")+" м³, низ "+(area*.3048*.3048).ToString("0.######")+" м².";
            try
            {
                double measuredVolume=instance.GetMaterialVolume(material.Id);
                double measuredArea=instance.GetMaterialArea(paint.Id,true);
                bool mismatch=Math.Abs(measuredVolume-volume)>volume*1e-5||Math.Abs(measuredArea-area)>area*1e-5;
                return summary+"\nПо материалам Revit: "+(measuredVolume*Math.Pow(.3048,3)).ToString("0.######")+" м³, окраска "+
                    (measuredArea*.3048*.3048).ToString("0.######")+" м²."+
                    (mismatch?"\nВнимание! Ведомость материалов расходится с расчётом. Проверьте материалы типа и фильтр «Как краска».":"");
            }
            catch(Exception ex) when(ex is Autodesk.Revit.Exceptions.InvalidOperationException||ex is Autodesk.Revit.Exceptions.ArgumentException)
            {return summary+"\nRevit не выдал количество материалов. Проверьте ведомость вручную.";}
        }
        private string SourceSignature(IList<Element> sources)
        {
            using(var memory=new MemoryStream())
            using(var writer=new BinaryWriter(memory,Encoding.UTF8,true))
            {
                foreach(var element in sources.OrderBy(e=>e.UniqueId,StringComparer.Ordinal))
                {
                    writer.Write(element.UniqueId);
                    var solids=new List<Solid>();
                    try
                    {
                        using(var options=new Options{DetailLevel=ViewDetailLevel.Fine,IncludeNonVisibleObjects=false})
                            WaterproofingUnion.Collect(element.get_Geometry(options),Transform.Identity,solids);
                        writer.Write(solids.Count);
                        foreach(var solid in solids)
                        {
                            writer.Write(solid.Volume);writer.Write(solid.Faces.Size);
                            foreach(Face face in solid.Faces)
                            {
                                writer.Write(face.Area);
                                using(var mesh=face.Triangulate())
                                {
                                    writer.Write(mesh.Vertices.Count);
                                    foreach(var point in mesh.Vertices){writer.Write(point.X);writer.Write(point.Y);writer.Write(point.Z);}
                                }
                            }
                        }
                    }
                    finally{foreach(var solid in solids)solid.Dispose();}
                }
                writer.Flush();
                using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(memory.ToArray())).Replace("-","");
            }
        }
        private void ShowFailure(IList<Element> sources,string failure,IList<double[][]> layerTriangles,double thicknessMm,double? accuracyMm,WaterproofingUnion input)
        {
            var dialog=new TaskDialog("ARV — "+Caption){MainInstruction="Слой не создан.",MainContent=failure,CommonButtons=TaskDialogCommonButtons.Close};
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,"Сохранить геометрию ошибки");
            if(dialog.Show()!=TaskDialogResult.CommandLink1)return;
            using(var picker=new System.Windows.Forms.SaveFileDialog{Title="Геометрия ошибки слоя",Filter="Геометрия (*.json)|*.json",FileName="ARV_слой_ошибка.json",AddExtension=true,OverwritePrompt=true})
            {
                if(picker.ShowDialog(new DiagnosticOwner(Owner))!=System.Windows.Forms.DialogResult.OK)return;
                try{WaterproofingDiagnostics.Save(picker.FileName,sources,null,input?.Body,input?.Origin,failure,layerTriangles,thicknessMm,accuracyMm);Report(Caption,"Геометрия сохранена.",new[]{picker.FileName});}
                catch(Exception error){Report(Caption,"Не удалось сохранить геометрию.",new[]{error.Message});}
            }
        }
        private sealed class DiagnosticOwner:System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle{get;}
            internal DiagnosticOwner(IntPtr handle){Handle=handle;}
        }

    }
}
