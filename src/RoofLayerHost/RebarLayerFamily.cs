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
            IList<Solid> bodies, Action<string> progress, bool nativeBlend = false)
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
                    }
                }
                finally{foreach(var s in volumes)s.Dispose();}
                familyDoc.Regenerate();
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

        private static Material MakeMaterial(Document source,Document target,Material material)
        {
            var result=new FilteredElementCollector(target).OfClass(typeof(Material)).Cast<Material>().FirstOrDefault(m=>m.Name==material.Name) ?? (Material)target.GetElement(Material.Create(target,material.Name));result.Color=material.Color;result.Transparency=material.Transparency;
            var asset=source.GetElement(material.StructuralAssetId) as PropertySetElement;
            if(asset!=null)using(var physical=asset.GetStructuralAsset())result.StructuralAssetId=PropertySetElement.Create(target,physical).Id;
            return result;
        }
        private sealed class Owner:Forms.IWin32Window{public IntPtr Handle{get;}internal Owner(IntPtr handle){Handle=handle;}}
    }
}
