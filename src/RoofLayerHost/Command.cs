using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using Forms=System.Windows.Forms;
namespace ARV.RoofLayerHost
{
    [Transaction(TransactionMode.Manual)]
    public sealed class Command:IExternalCommand
    {
        private const string Caption="ARV — Бетонный слой · 1.34.0";
        public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)
        {
            var ui=data.Application;var uidoc=ui.ActiveUIDocument;
            if(uidoc==null||uidoc.Document.IsFamilyDocument){TaskDialog.Show(Caption,"Откройте проект.");return Result.Cancelled;}
            var doc=uidoc.Document;Document familyDoc=null;Solid original=null;var bodies=new List<Solid>();string folder=null;string stage="Выбор крыш";
            if(doc.IsReadOnly){TaskDialog.Show(Caption,"Проект открыт только для чтения.");return Result.Cancelled;}
            try
            {
                var roofs=uidoc.Selection.PickObjects(ObjectType.Element,new RoofFilter(),"Выберите готовую крышу или несколько крыш одного типа, затем «Готово».")
                    .Select(r=>(RoofBase)doc.GetElement(r.ElementId)).GroupBy(r=>r.Id).Select(g=>g.First()).ToList();
                if(roofs.Count==0)return Result.Cancelled;
                if(roofs.Any(r=>r.GetTypeId()!=roofs[0].GetTypeId()))throw new InvalidOperationException("За один запуск выбирайте крыши одного типа.");
                var type=(RoofType)doc.GetElement(roofs[0].GetTypeId());
                IList<CompoundStructureLayer> layers;
                using(var cs=type.GetCompoundStructure())
                {
                    if(cs==null||cs.IsVerticallyCompound||cs.VariableLayerIndex>=0)throw new InvalidOperationException("Поддерживается постоянная толщина слоёв; переменный или вертикально составной слой не переносится.");
                    layers=cs.GetLayers();
                }
                int index=ChooseLayer(doc,type.Name,layers);if(index<0)return Result.Cancelled;
                var plan=LayerPlan.Create(layers.Select(l=>l.Width).ToList(),index);
                var sourceMaterial=doc.GetElement(layers[index].MaterialId) as Material;
                if(sourceMaterial==null)throw new InvalidOperationException("Назначьте материал выбранному слою крыши.");
                string tag="ARV_RLH|layer="+index+"|roofs="+string.Join(";",roofs.Select(r=>r.UniqueId).OrderBy(x=>x));
                var existing=new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                    .FirstOrDefault(f=>f.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString()==tag);
                if(existing!=null)
                {
                    string display=ResultView.Show(uidoc,existing,index+1);
                    TaskDialog.Show(Caption,"Основа этого слоя уже существует. Новая копия не создавалась.\n\n"+display);return Result.Succeeded;
                }
                stage="Выбор шаблона";string template=FindTemplate(ui);if(template==null)return Result.Cancelled;
                var ids=roofs.Select(r=>r.Id).ToList();var tops=roofs.Select(Geometry.SampleTops).ToList();
                var sourceSolids=new List<Solid>();XYZ anchor;
                try
                {
                    foreach(var roof in roofs)sourceSolids.AddRange(Geometry.Solids(roof));
                    if(sourceSolids.Count==0)throw new InvalidOperationException("В выбранных крышах нет объёма.");
                    double x=double.PositiveInfinity,y=x,z=x;
                    foreach(var solid in sourceSolids)using(var box=solid.GetBoundingBox())for(int k=0;k<8;k++)
                    {
                        var p=box.Transform.OfPoint(new XYZ((k&1)==0?box.Min.X:box.Max.X,(k&2)==0?box.Min.Y:box.Max.Y,(k&4)==0?box.Min.Z:box.Max.Z));
                        x=Math.Min(x,p.X);y=Math.Min(y,p.Y);z=Math.Min(z,p.Z);
                    }
                    stage="Контрольный объём исходных крыш: объединение";anchor=new XYZ(x,y,z);original=Geometry.Union(sourceSolids,anchor);
                }
                finally{foreach(var s in sourceSolids)s.Dispose();}
                bool unique=layers.Count(l=>l.Width>1e-9&&l.MaterialId==sourceMaterial.Id)==1;
                double expected=unique?roofs.Sum(r=>r.GetMaterialVolume(sourceMaterial.Id)):-1;
                if(unique&&expected<=1e-9)throw new InvalidOperationException("Не удалось получить контрольный объём материала из исходных крыш.");
                double sourceVolume=roofs.Sum(r=>{var ss=Geometry.Solids(r);try{return ss.Sum(s=>s.Volume);}finally{foreach(var s in ss)s.Dispose();}});
                ElementId levelId=roofs[0].get_Parameter(BuiltInParameter.ROOF_BASE_LEVEL_PARAM)?.AsElementId();
                var level=doc.GetElement(levelId??ElementId.InvalidElementId) as Level;
                if(level==null)level=new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l=>Math.Abs(l.Elevation-anchor.Z)).FirstOrDefault();
                if(level==null)throw new InvalidOperationException("В проекте не найден уровень для размещения основы.");
                stage="Выделение слоя: верхняя граница "+(plan.Before*304.8).ToString("0.###")+" мм, нижняя "+(plan.Through*304.8).ToString("0.###")+" мм";
                using(var temporary=new TransactionGroup(doc,"ARV — временное выделение слоя крыши"))
                {
                    temporary.Start();
                    try
                    {
                        using(var tx=new Transaction(doc,"ARV — временные толщины"))
                        {
                            tx.Start();
                            var through=new List<Solid>();var before=new List<Solid>();
                            try
                            {
                                if(Math.Abs(plan.Through-plan.Total)<1e-9)through.Add(SolidUtils.CreateTransformed(original,Transform.Identity));
                                else through=Geometry.PrefixParts(doc,roofs,type,plan.Through,sourceMaterial.Id,anchor,tops,original,note=>stage=note);
                                if(plan.Before<=1e-9)
                                {
                                    // The upper layer is already present; do not union or subtract it.
                                    bodies.AddRange(through);through.Clear();
                                }
                                else
                                {
                                    before=Geometry.PrefixParts(doc,roofs,type,plan.Before,sourceMaterial.Id,anchor,tops,original,note=>stage=note);
                                    stage="Выбранный внутренний слой: объединение границ перед вычитанием";
                                    using(var outer=Geometry.Union(through,XYZ.Zero))using(var inner=Geometry.Union(before,XYZ.Zero))
                                    {
                                        stage="Выбранный внутренний слой: вычитание верхней границы из нижней";
                                        bodies.Add(BooleanOperationsUtils.ExecuteBooleanOperation(outer,inner,BooleanOperationsType.Difference));
                                    }
                                }
                                stage="Проверка объёма выделенного слоя";LayerPlan.CheckVolume(bodies.Sum(s=>s.Volume),expected);
                                stage="Проверка вложенности слоя: поверхности и вертикальные сечения";
                                SolidValidation.Contains(original,bodies);
                                stage="Фиксация временной геометрии";Geometry.Commit(tx);
                            }
                            finally{foreach(var solid in through)solid.Dispose();foreach(var solid in before)solid.Dispose();}
                        }
                        // The source transaction is closed before the separate family is edited.
                        stage="Создание семейства";familyDoc=ui.Application.NewFamilyDocument(template);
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
                                foreach(var volume in volumes)using(var copy=Geometry.MaterialBody(volume,mat.Id))
                                {
                                    var form=FreeFormElement.Create(familyDoc,copy);createdForms.Add(form);
                                    var mp=form.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);if(mp!=null&&!mp.IsReadOnly)mp.Set(mat.Id);
                                }
                            }
                            finally{foreach(var s in volumes)s.Dispose();}
                            familyDoc.Regenerate();
                            stage="Проверка геометрии внутри семейства до размещения";
                            var familyBodies=new List<Solid>();
                            try
                            {
                                foreach(var form in createdForms)familyBodies.AddRange(Geometry.Solids(form));
                                SolidValidation.Same(bodies,familyBodies);
                            }
                            finally{foreach(var solid in familyBodies)solid.Dispose();}
                            Geometry.Commit(tx);
                        }
                        folder=Path.Combine(Path.GetTempPath(),"ARV-RoofLayer-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
                        familyDoc.SaveAs(Path.Combine(folder,"ARV_ОсноваАрматуры_Слой"+(index+1)+"_"+Guid.NewGuid().ToString("N")+".rfa"),new SaveAsOptions());
                    }
                    finally
                    {
                        if(temporary.GetStatus()==TransactionStatus.Started&&temporary.RollBack()!=TransactionStatus.RolledBack)
                            throw new InvalidOperationException("Revit не подтвердил восстановление исходных крыш.");
                    }
                }
                stage="Проверка восстановления исходных крыш";
                foreach(var id in ids)if(doc.GetElement(id)?.GetTypeId()!=type.Id)throw new InvalidOperationException("Проверка восстановления исходного типа крыши не пройдена.");
                var restored=ids.Select(id=>(RoofBase)doc.GetElement(id)).ToList();
                double restoredVolume=0;foreach(var roof in restored){var ss=Geometry.Solids(roof);try{restoredVolume+=ss.Sum(s=>s.Volume);}finally{foreach(var s in ss)s.Dispose();}}
                if(Math.Abs(restoredVolume-sourceVolume)>Math.Max(1e-7,sourceVolume*1e-7))throw new InvalidOperationException("Проверка восстановления объёма исходных крыш не пройдена.");
                stage="Загрузка и проверка основы арматуры";
                ElementId resultId;
                using(var group=new TransactionGroup(doc,"ARV — основа арматуры из слоя крыши"))
                {
                    group.Start();var family=familyDoc.LoadFamily(doc);
                    if(family==null)throw new InvalidOperationException("Семейство не загружено.");
                    using(var tx=new Transaction(doc,"ARV — разместить основу"))
                    {
                        tx.Start();var symbol=(FamilySymbol)doc.GetElement(family.GetFamilySymbolIds().First());if(!symbol.IsActive)symbol.Activate();doc.Regenerate();
                        stage="Размещение и совмещение новой основы с исходными координатами";
                        var instance=doc.Create.NewFamilyInstance(new XYZ(anchor.X,anchor.Y,0),symbol,level,StructuralType.NonStructural);doc.Regenerate();
                        var placementDelta=Placement.Align(doc,instance,anchor);
                        stage="Проверка основы арматуры после совмещения (перенос X/Y/Z, мм: "+(placementDelta.X*304.8).ToString("0.###")+" / "+(placementDelta.Y*304.8).ToString("0.###")+" / "+(placementDelta.Z*304.8).ToString("0.###")+")";
                        var comment=instance.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                        if(comment==null||comment.IsReadOnly||!comment.Set(tag))throw new InvalidOperationException("Не удалось записать связь с исходной крышей.");
                        var host=RebarHostData.GetRebarHostData(instance);
                        if(host==null||!host.IsValidHost())throw new InvalidOperationException("Revit не признал созданное семейство допустимой основой арматуры. Загрузка отменена.");
                        var actual=Geometry.Solids(instance);
                        try
                        {
                            stage="Проверка геометрии после размещения (точка совмещена; поправка X/Y/Z, мм: "+(placementDelta.X*304.8).ToString("0.###")+" / "+(placementDelta.Y*304.8).ToString("0.###")+" / "+(placementDelta.Z*304.8).ToString("0.###")+")";
                            var local=new List<Solid>();
                            try
                            {
                                foreach(var solid in actual)local.Add(SolidUtils.CreateTransformed(solid,Transform.CreateTranslation(-anchor)));
                                SolidValidation.Same(bodies,local);
                            }
                            finally{foreach(var solid in local)solid.Dispose();}
                        }
                        finally{foreach(var s in actual)s.Dispose();}
                        resultId=instance.Id;Geometry.Commit(tx);
                    }
                    if(group.Assimilate()!=TransactionStatus.Committed)throw new InvalidOperationException("Не удалось подтвердить создание основы.");
                }
                string displayResult=ResultView.Show(uidoc,(FamilyInstance)doc.GetElement(resultId),index+1);
                TaskDialog.Show(Caption,"Создана отдельная основа для арматуры.\nСлой "+(index+1)+": "+sourceMaterial.Name+", "+(plan.Width*304.8).ToString("0.###")+" мм.\nRevit подтвердил допустимость основы.\n\n"+displayResult+"\n\nИсходная крыша восстановлена и сохранена. Слой продублирован: учитывайте это в спецификациях. Автоматической связи при изменении крыши нет.");
                return Result.Succeeded;
            }
            catch(Autodesk.Revit.Exceptions.OperationCanceledException){return Result.Cancelled;}
            catch(Autodesk.Revit.Exceptions.RegenerationFailedException ex){message=ex.Message;return Result.Failed;}
            catch(System.InvalidOperationException ex){TaskDialog.Show(Caption,stage+"\n\n"+ex.Message);return Result.Cancelled;}
            catch(Exception ex){message=stage+": "+ex.Message;return Result.Failed;}
            finally
            {
                familyDoc?.Close(false);foreach(var body in bodies)body.Dispose();original?.Dispose();
                if(folder!=null)
                    try
                    {
                        string tempRoot=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                        string target=Path.GetFullPath(folder);
                        if(target.StartsWith(tempRoot,StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(target).StartsWith("ARV-RoofLayer-",StringComparison.Ordinal))Directory.Delete(target,true);
                    }
                    catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        private static Material MakeMaterial(Document source,Document target,Material material)
        {
            var result=new FilteredElementCollector(target).OfClass(typeof(Material)).Cast<Material>().FirstOrDefault(m=>m.Name==material.Name) ?? (Material)target.GetElement(Material.Create(target,material.Name));result.Color=material.Color;result.Transparency=material.Transparency;
            var asset=source.GetElement(material.StructuralAssetId) as PropertySetElement;
            if(asset!=null)using(var physical=asset.GetStructuralAsset())result.StructuralAssetId=PropertySetElement.Create(target,physical).Id;
            return result;
        }
        private static int ChooseLayer(Document doc,string name,IList<CompoundStructureLayer> layers)
        {
            var physical=Enumerable.Range(0,layers.Count).Where(i=>layers[i].Width>1e-9).ToList();if(physical.Count==0)throw new InvalidOperationException("Нет объёмных слоёв.");int page=0;
            Func<int,string> label=i=>"Слой "+(i+1)+" сверху: "+(doc.GetElement(layers[i].MaterialId)?.Name??"Материал не задан")+" — "+(layers[i].Width*304.8).ToString("0.###")+" мм";
            while(true)
            {
                var current=physical.Skip(page*3).Take(3).ToList();var dialog=new TaskDialog("ARV — выбор слоя")
                {MainInstruction="Какой слой сделать основой арматуры?",MainContent="Тип крыши: "+name+"\nСлои перечислены сверху вниз. Нулевая мембрана не имеет объёма.",CommonButtons=TaskDialogCommonButtons.Cancel,
                 ExpandedContent=string.Join("\n",Enumerable.Range(0,layers.Count).Select(label))};
                for(int k=0;k<current.Count;k++)dialog.AddCommandLink((TaskDialogCommandLinkId)((int)TaskDialogCommandLinkId.CommandLink1+k),label(current[k]));
                if(physical.Count>3)dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink4,"Следующие слои");
                var answer=dialog.Show();if(answer==TaskDialogResult.CommandLink4){page=(page+1)%((physical.Count+2)/3);continue;}
                for(int k=0;k<current.Count;k++)if(answer==(TaskDialogResult)((int)TaskDialogResult.CommandLink1+k))return current[k];
                return -1;
            }
        }
        private static string FindTemplate(UIApplication ui)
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
        private sealed class RoofFilter:ISelectionFilter{public bool AllowElement(Element e)=>e is RoofBase;public bool AllowReference(Reference r,XYZ p)=>false;}
        private sealed class Owner:Forms.IWin32Window{public IntPtr Handle{get;}internal Owner(IntPtr handle){Handle=handle;}}
    }
}
