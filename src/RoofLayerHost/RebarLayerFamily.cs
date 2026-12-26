using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Forms = System.Windows.Forms;

namespace ARV.RoofLayerHost
{
    public static class RebarLayerFamily
    {
        public static string Show(UIDocument ui, FamilyInstance instance, string name) =>
            ResultView.Show(ui, instance, name);

        public static string FindTemplate(UIApplication ui)
        {
            var names=new[]{"Metric Generic Model.rft","Метрическая система, типовая модель.rft","Metric Structural Foundation.rft","Метрическая система, фундамент несущей конструкции.rft"};
            var roots=new[]{ui.Application.FamilyTemplatePath,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"Autodesk","RVT "+ui.Application.VersionNumber,"Family Templates")};
            foreach(var root in roots.Where(Directory.Exists).Distinct())
            {
                var files=Directory.EnumerateFiles(root,"*.rft",SearchOption.AllDirectories).Where(p=>names.Contains(Path.GetFileName(p),StringComparer.OrdinalIgnoreCase)).OrderBy(p=>Array.IndexOf(names,Path.GetFileName(p))).ToList();
                if(files.Count>0)return files[0];
            }
            using(var picker=new Forms.OpenFileDialog{Title="Выберите обычный метрический шаблон типовой модели",Filter="Шаблон Revit (*.rft)|*.rft",CheckFileExists=true})
                return picker.ShowDialog(new Owner(ui.MainWindowHandle))==Forms.DialogResult.OK?picker.FileName:null;
        }

        public static void Build(Document doc, Document familyDoc, Material sourceMaterial,
            IList<Solid> bodies, Action<string> progress, bool nativeBlend = false, Material paintMaterial = null, string typeName = null, double layerThickness = 0,
            IList<Tuple<XYZ,XYZ>> paintSamples = null, double expectedPaintArea = 0, double paintSampleTolerance = 1e-6)
        {
            using(var tx=new Transaction(familyDoc,"ARV — основа арматуры"))
            {
                tx.Start();
                familyDoc.OwnerFamily.FamilyCategory=familyDoc.Settings.Categories.get_Item(BuiltInCategory.OST_GenericModel);
                if(familyDoc.OwnerFamily.FamilyPlacementType!=FamilyPlacementType.OneLevelBased)throw new InvalidOperationException("Нужен обычный метрический шаблон типовой модели без основы и адаптивных точек.");
                var flag=familyDoc.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_CAN_HOST_REBAR);
                if(flag==null||flag.StorageType!=StorageType.Integer)throw new InvalidOperationException("Шаблон не содержит настройки основы арматуры.");
                if(flag.AsInteger()!=1&&(flag.IsReadOnly||!flag.Set(1)||flag.AsInteger()!=1))throw new InvalidOperationException("Шаблон не позволяет включить основу арматуры.");
                var behavior=familyDoc.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_STRUCT_MATERIAL_TYPE);
                if(behavior!=null&&!behavior.IsReadOnly)behavior.Set((int)StructuralMaterialType.Concrete);
                var mat=MakeMaterial(doc,familyDoc,sourceMaterial);
                var manager = familyDoc.FamilyManager;
                FamilyParameter volumeParameter = null, paintParameter = null;
                if (paintMaterial != null)
                {
                    if (!nativeBlend || string.IsNullOrWhiteSpace(typeName) || !(layerThickness > 0))
                        throw new InvalidOperationException("Не заданы имя типа и толщина окрашиваемого слоя.");
                    if (manager.CurrentType == null) manager.NewType(typeName);
                    else manager.RenameCurrentType(typeName);
                    // A plain unhosted generic template may have pre-existing types.
                    // Keep exactly one type so Load cannot choose an unrelated default.
                    foreach (var other in manager.Types.Cast<FamilyType>().Where(t => t.Name != typeName).ToList())
                    {
                        manager.CurrentType = other;
                        manager.DeleteCurrentType();
                    }
                    manager.CurrentType = manager.Types.Cast<FamilyType>().Single();
                    volumeParameter = manager.AddParameter("Материал объем", GroupTypeId.Materials, SpecTypeId.Reference.Material, false);
                    paintParameter = manager.AddParameter("Материал краска", GroupTypeId.Materials, SpecTypeId.Reference.Material, false);
                    manager.Set(volumeParameter, mat.Id);
                    var paint = paintMaterial.Id == sourceMaterial.Id ? mat : MakeMaterial(doc, familyDoc, paintMaterial);
                    manager.Set(paintParameter, paint.Id);
                }
                var createdForms=new List<FreeFormElement>();
                var volumes=new List<Solid>();
                try{foreach(var body in bodies)volumes.AddRange(SolidUtils.SplitVolumes(body));}
                catch{foreach(var solid in volumes)solid.Dispose();throw;}
                try
                {
                    foreach(var volume in volumes)using(var copy = nativeBlend ? SolidUtils.CreateTransformed(volume, Transform.Identity) : Geometry.MaterialBody(volume,mat.Id))
                    {
                        var form=FreeFormElement.Create(familyDoc,copy);createdForms.Add(form);
                        var mp=form.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);if(mp!=null&&!mp.IsReadOnly)mp.Set(mat.Id);
                        if (nativeBlend && (mp == null || mp.AsElementId() != mat.Id))
                            throw new InvalidOperationException("Не удалось назначить материал слоя.");
                        if (volumeParameter != null)
                        {
                            if (mp == null || !manager.CanElementParameterBeAssociated(mp))
                                throw new InvalidOperationException("Материал тела нельзя связать с параметром типа.");
                            manager.AssociateElementParameterToFamilyParameter(mp, volumeParameter);
                            if (manager.GetAssociatedFamilyParameter(mp)?.Id != volumeParameter.Id)
                                throw new InvalidOperationException("Не удалось связать материал тела с параметром типа.");
                        }
                    }
                }
                finally{foreach(var s in volumes)s.Dispose();}
                familyDoc.Regenerate();
                if (paintParameter != null)
                {
                    progress("Окраска нижних поверхностей параметром типа");
                    double paintedArea = 0;
                    foreach (var form in createdForms)
                    using (var options = new Options { DetailLevel = ViewDetailLevel.Fine })
                    {
                        var solids = form.get_Geometry(options).OfType<Solid>().Where(s => s.Volume > 1e-12).ToList();
                        if (solids.Count == 0) throw new InvalidOperationException("В теле слоя не найдена геометрия для окраски.");
                        foreach (var solid in solids)
                        {
                            var bottoms = paintSamples == null
                                ? new List<PlanarFace> { LayerBottomFace.Find(solid.Faces.OfType<PlanarFace>(), layerThickness) }
                                : solid.Faces.OfType<PlanarFace>().Where(face => HasPaintSample(face, paintSamples, paintSampleTolerance)).ToList();
                            if (bottoms.Count == 0) throw new InvalidOperationException("Не найдена нижняя поверхность расчётного тела для окраски.");
                            foreach (var bottom in bottoms)
                            {
                                familyDoc.Paint(form.Id, bottom, paintParameter);
                                if (!familyDoc.IsPainted(form.Id, bottom))
                                    throw new InvalidOperationException("Revit не подтвердил окраску нижней поверхности.");
                                paintedArea += bottom.Area;
                            }
                        }
                    }
                    familyDoc.Regenerate();
                    if (paintSamples != null && Math.Abs(paintedArea - expectedPaintArea) > Math.Max(1e-6, expectedPaintArea * 1e-6))
                        throw new InvalidOperationException("Площадь нижней окраски отличается от расчётной. Семейство не загружено.");
                }
                progress("Проверка геометрии внутри семейства до размещения");
                var familyBodies=new List<Solid>();
                try
                {
                    foreach(var form in createdForms)familyBodies.AddRange(Geometry.Solids(form));
                    SolidValidation.Same(bodies,familyBodies, familyCopy: true);
                }
                finally{foreach(var solid in familyBodies)solid.Dispose();}
                Geometry.Commit(tx);
            }
        }

        public static ElementId Load(Document doc, Document familyDoc, Level level, XYZ anchor,
            string tag, IList<Solid> bodies, Action<string> progress)
        {
            ElementId resultId;
            using(var group=new TransactionGroup(doc,"ARV — основа арматуры"))
            {
                group.Start();var family=familyDoc.LoadFamily(doc);
                if(family==null)throw new InvalidOperationException("Семейство не загружено.");
                using(var tx=new Transaction(doc,"ARV — разместить основу"))
                {
                    tx.Start();var symbol=(FamilySymbol)doc.GetElement(family.GetFamilySymbolIds().First());if(!symbol.IsActive)symbol.Activate();doc.Regenerate();
                    progress("Размещение и совмещение новой основы с исходными координатами");
                    var instance=doc.Create.NewFamilyInstance(new XYZ(anchor.X,anchor.Y,0),symbol,level,StructuralType.NonStructural);doc.Regenerate();
                    var placementDelta=Placement.Align(doc,instance,anchor);
                    progress("Проверка основы арматуры после совмещения (перенос X/Y/Z, мм: "+(placementDelta.X*304.8).ToString("0.###")+" / "+(placementDelta.Y*304.8).ToString("0.###")+" / "+(placementDelta.Z*304.8).ToString("0.###")+")");
                    var comment=instance.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                    if(comment==null||comment.IsReadOnly||!comment.Set(tag))throw new InvalidOperationException("Не удалось записать связь с источником.");
                    var host=RebarHostData.GetRebarHostData(instance);
                    if(host==null||!host.IsValidHost())throw new InvalidOperationException("Revit не признал созданное семейство допустимой основой арматуры. Загрузка отменена.");
                    var actual=Geometry.Solids(instance);
                    try
                    {
                        progress("Проверка геометрии после размещения (точка совмещена; поправка X/Y/Z, мм: "+(placementDelta.X*304.8).ToString("0.###")+" / "+(placementDelta.Y*304.8).ToString("0.###")+" / "+(placementDelta.Z*304.8).ToString("0.###")+")");
                        var local=new List<Solid>();
                        try
                        {
                            foreach(var solid in actual)local.Add(SolidUtils.CreateTransformed(solid,Transform.CreateTranslation(-anchor)));
                            SolidValidation.Same(bodies,local, familyCopy: true);
                        }
                        finally{foreach(var solid in local)solid.Dispose();}
                    }
                    finally{foreach(var s in actual)s.Dispose();}
                    resultId=instance.Id;Geometry.Commit(tx);
                }
                if(group.Assimilate()!=TransactionStatus.Committed)throw new InvalidOperationException("Не удалось подтвердить создание основы.");
            }
            return resultId;
        }

        private static bool HasPaintSample(PlanarFace face, IList<Tuple<XYZ,XYZ>> samples, double tolerance)
        {
            using (var box = face.GetBoundingBox())
            {
                var corners = new[] { face.Evaluate(box.Min), face.Evaluate(box.Max),
                    face.Evaluate(new UV(box.Min.U, box.Max.V)), face.Evaluate(new UV(box.Max.U, box.Min.V)) };
                double minX=corners.Min(p=>p.X)-tolerance,maxX=corners.Max(p=>p.X)+tolerance;
                double minY=corners.Min(p=>p.Y)-tolerance,maxY=corners.Max(p=>p.Y)+tolerance;
                double minZ=corners.Min(p=>p.Z)-tolerance,maxZ=corners.Max(p=>p.Z)+tolerance;
                foreach(var sample in samples)
                {
                    var p=sample.Item1;
                    if(p.X<minX||p.X>maxX||p.Y<minY||p.Y>maxY||p.Z<minZ||p.Z>maxZ ||
                        face.FaceNormal.DotProduct(sample.Item2)<1-1e-7 ||
                        Math.Abs((p-face.Origin).DotProduct(face.FaceNormal))>tolerance)continue;
                    using(var projection=face.Project(p))
                        if(projection!=null&&projection.Distance<=tolerance&&face.IsInside(projection.UVPoint))return true;
                }
            }
            return false;
        }

        private static Material MakeMaterial(Document source,Document target,Material material)
        {
            var result=new FilteredElementCollector(target).OfClass(typeof(Material)).Cast<Material>().FirstOrDefault(m=>m.Name==material.Name) ?? (Material)target.GetElement(Material.Create(target,material.Name));result.Color=material.Color;result.Transparency=material.Transparency;
            var asset=source.GetElement(material.StructuralAssetId) as PropertySetElement;
            if(asset!=null)using(var physical=asset.GetStructuralAsset())result.StructuralAssetId=(new FilteredElementCollector(target).OfClass(typeof(PropertySetElement)).Cast<PropertySetElement>()
                .FirstOrDefault(existing => existing.Name == physical.Name) ?? PropertySetElement.Create(target,physical)).Id;
            return result;
        }
        private sealed class Owner:Forms.IWin32Window{public IntPtr Handle{get;}internal Owner(IntPtr handle){Handle=handle;}}
    }
}
