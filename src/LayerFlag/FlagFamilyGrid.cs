using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    // Выполняется в отдельном документе семейства только пользовательской командой Revit.
    internal static class FlagFamilyGrid
    {
        private sealed class Candidate
        {
            public Element Element; public List<Line> Lines;
        }
        private sealed class Grid
        {
            public double Left,Right,Bottom,Z,LeftFactor,RightFactor;
            public List<Candidate> Members;
        }
        private sealed class State
        {
            public FamilyType Type;public int Count,Side,Position,Bend;public double Width,Height,Arrow;
        }
        private static double Mm(double value)=>UnitUtils.ConvertToInternalUnits(value,UnitTypeId.Millimeters);
        private static string Number(double feet)=>UnitUtils.ConvertFromInternalUnits(feet,UnitTypeId.Millimeters).ToString("R",CultureInfo.InvariantCulture)+" mm";
        private static bool Near(double a,double b)=>Math.Abs(a-b)<Mm(0.01);
        private static FamilyParameter Find(FamilyManager manager,string english)=>manager.Parameters.Cast<FamilyParameter>().Single(p=>p.Definition.Name==FlagFamily.Names[english]);
        // Не скрываем вложенное семейство, если в нём есть текст или другие вложения.
        public static HashSet<int> LineFamilies(Document doc)
        {
            var result=new HashSet<int>();
            foreach(var family in FlagFamilyDiagnostics.Elements(doc).OfType<FamilyInstance>().Select(i=>i.Symbol.Family).GroupBy(f=>f.Id.IntegerValue).Select(g=>g.First()).ToList())
            {
                if(!family.IsEditable)continue;
                var nested=doc.EditFamily(family);
                try
                {
                    if(!new FilteredElementCollector(nested).OfClass(typeof(TextElement)).Any() && !new FilteredElementCollector(nested).OfClass(typeof(FamilyInstance)).Any())result.Add(family.Id.IntegerValue);
                }
                finally{nested.Close(false);}
            }
            return result;
        }
        private static List<Line> Lines(GeometryElement geometry,Transform transform)
        {
            var result=new List<Line>();if(geometry==null)return result;
            foreach(var item in geometry)
            {
                var line=item as Line;
                if(line!=null){result.Add(Line.CreateBound(transform.OfPoint(line.GetEndPoint(0)),transform.OfPoint(line.GetEndPoint(1))));continue;}
                var instance=item as GeometryInstance;
                if(instance!=null)using(var symbol=instance.GetSymbolGeometry())result.AddRange(Lines(symbol,transform.Multiply(instance.Transform)));
            }
            return result;
        }
        private static List<Candidate> Candidates(Document doc,double width,HashSet<int> lineFamilies,bool includeHidden=false)
        {
            var result=new List<Candidate>();
            foreach(var element in FlagFamilyDiagnostics.Elements(doc))
            {
                List<Line> lines;var curve=element as CurveElement;var nested=element as FamilyInstance;
                if(curve!=null)
                {
                    var line=curve.GeometryCurve as Line;if(line==null)continue;lines=new List<Line>{line};
                }
                else if(nested!=null && nested.SuperComponent==null && lineFamilies.Contains(nested.Symbol.Family.Id.IntegerValue))
                {
                    using(var options=new Options{IncludeNonVisibleObjects=includeHidden,ComputeReferences=false})
                    using(var geometry=nested.GetOriginalGeometry(options))lines=Lines(geometry,nested.GetTransform());
                }
                else continue;
                if(lines.Count==0 || lines.Any(line=>!Near(line.GetEndPoint(0).Y,line.GetEndPoint(1).Y)||!Near(line.GetEndPoint(0).Z,line.GetEndPoint(1).Z)||!Near(line.Length,width)))continue;
                result.Add(new Candidate{Element=element,Lines=lines});
            }
            return result;
        }
        private static Grid Read(Document doc,int count,double width,double height,HashSet<int> lineFamilies)
        {
            var candidates=Candidates(doc,width,lineFamilies).Where(c=>c.Element.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM)?.AsInteger()!=0).ToList();
            var matches=new List<Grid>();
            foreach(var candidate in candidates)
            {
                var seed=candidate.Lines[0];double left=Math.Min(seed.GetEndPoint(0).X,seed.GetEndPoint(1).X),right=left+width,z=seed.GetEndPoint(0).Z;
                var members=candidates.Where(c=>c.Lines.All(line=>Near(Math.Min(line.GetEndPoint(0).X,line.GetEndPoint(1).X),left)&&Near(line.GetEndPoint(0).Z,z))).ToList();
                var ys=members.SelectMany(c=>c.Lines).Select(line=>line.GetEndPoint(0).Y).OrderBy(y=>y).ToList();var unique=new List<double>();
                foreach(double y in ys)if(unique.Count==0||!Near(unique.Last(),y))unique.Add(y);
                if(unique.Count==count && unique.Skip(1).Select((y,i)=>Near(y-unique[i],height)).All(valid=>valid) && !matches.Any(grid=>Near(grid.Left,left)&&Near(grid.Bottom,unique[0])&&Near(grid.Z,z)))matches.Add(new Grid{Left=left,Right=right,Bottom=unique[0],Z=z,Members=members});
            }
            if(matches.Count==1)return matches[0];
            throw new InvalidOperationException("Не удалось однозначно распознать сетку из "+count+" линий шириной "+Number(width)+". Семейство не изменено.");
        }
        private static FamilyParameter Parameter(FamilyManager manager,string name,ForgeTypeId spec,bool instance=true)=>manager.AddParameter(name,GroupTypeId.Graphics,spec,instance);
        private static void Hide(Document doc,IList<Candidate> candidates)
        {
            var manager=doc.FamilyManager;var ids=new HashSet<int>(candidates.Select(c=>c.Element.Id.IntegerValue));
            var hidden=Parameter(manager,"ARV_Исходная сетка",SpecTypeId.Boolean.YesNo);manager.SetFormula(hidden,"1 = 0");var processed=new HashSet<int>();
            foreach(var member in candidates)
            {
                var visible=member.Element.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                if(visible==null)throw new InvalidOperationException("Линия исходной сетки ["+member.Element.Id+"] не имеет параметра видимости.");
                var associated=manager.GetAssociatedFamilyParameter(visible);
                if(associated!=null)
                {
                    if(!processed.Add(associated.Id.IntegerValue))continue;
                    if(associated.AssociatedParameters.Cast<Parameter>().Any(p=>!ids.Contains(p.Element.Id.IntegerValue)))throw new InvalidOperationException("Параметр «"+associated.Definition.Name+"» управляет также другими элементами. Его видимость не менялась.");
                    manager.SetFormula(associated,"1 = 0");
                }
                else
                {
                    if(!manager.CanElementParameterBeAssociated(visible))throw new InvalidOperationException("Не удалось связать видимость линии ["+member.Element.Id+"].");
                    manager.AssociateElementParameterToFamilyParameter(visible,hidden);
                }
            }
            doc.Regenerate();
        }
        private static ReferencePlane Plane(Document doc,View view,string name,XYZ a,XYZ b,bool pinned)
        {
            var plane=doc.FamilyCreate.NewReferencePlane(a,b,XYZ.BasisZ,view);plane.Name=name;plane.Pinned=pinned;return plane;
        }
        private static void Dimension(Document doc,View view,XYZ a,XYZ b,Reference first,Reference second,FamilyParameter label)
        {
            var references=new ReferenceArray();references.Append(first);references.Append(second);
            var dimension=doc.FamilyCreate.NewLinearDimension(view,Line.CreateBound(a,b),references);dimension.FamilyLabel=label;
        }
        private static void Make(Document doc,Grid[] grids,FamilyParameter[] masks,List<SymbolicCurve> generated)
        {
            var manager=doc.FamilyManager;var width=Find(manager,"Width");var height=Find(manager,"Row Height");var count=Find(manager,"Row Count");var side=Find(manager,"Right");
            var view=new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v=>!v.IsTemplate).OrderBy(v=>v.Id.IntegerValue).FirstOrDefault();
            if(view==null)throw new InvalidOperationException("В семействе нет плана для параметрической сетки.");
            if(!Near(grids[0].Bottom,grids[1].Bottom)||!Near(grids[0].Z,grids[1].Z))throw new InvalidOperationException("Стороны флажка имеют разные основания сетки.");
            double z=grids[0].Z,bottom=grids[0].Bottom,pitch=manager.CurrentType.AsDouble(height).Value;
            var sketch=SketchPlane.Create(doc,Autodesk.Revit.DB.Plane.CreateByNormalAndOrigin(XYZ.BasisZ,new XYZ(0,0,z)));
            double farX=-Mm(1000),farY=bottom-FamilyTextLayout.MaximumLines*pitch;
            var vertical=Plane(doc,view,"ARV_Опора X",new XYZ(farX,-Mm(10),z),new XYZ(farX,Mm(10),z),true);
            var basis=Plane(doc,view,"ARV_Основание строк",new XYZ(-Mm(10),bottom,z),new XYZ(Mm(10),bottom,z),true);
            var horizontal=Plane(doc,view,"ARV_Опора Y",new XYZ(-Mm(10),farY,z),new XYZ(Mm(10),farY,z),false);
            var depth=Parameter(manager,"ARV_Глубина сетки",SpecTypeId.Length);manager.SetFormula(depth,FamilyTextLayout.MaximumLines+" * "+height.Definition.Name);
            doc.Regenerate();Dimension(doc,view,new XYZ(-Mm(12),farY,z),new XYZ(-Mm(12),bottom,z),horizontal.GetReference(),basis.GetReference(),depth);
            var levels=new FamilyParameter[masks.Length];
            for(int i=0;i<masks.Length;i++)
            {
                levels[i]=Parameter(manager,"ARV_Отметка "+(i+1).ToString("00"),SpecTypeId.Length);
                manager.SetFormula(levels[i],"("+FamilyTextLayout.MaximumLines+" + "+count.Definition.Name+" - "+(i+1)+") * "+height.Definition.Name);
            }
            var start=Parameter(manager,"ARV_Левый край",SpecTypeId.Length);var end=Parameter(manager,"ARV_Правый край",SpecTypeId.Length);
            Func<Grid,bool,string> edge=(grid,last)=>Number((last?grid.Right:grid.Left)-(last?grid.RightFactor:grid.LeftFactor)*Mm(40)-farX)+" + ("+(last?grid.RightFactor:grid.LeftFactor).ToString("R",CultureInfo.InvariantCulture)+") * "+width.Definition.Name;
            manager.SetFormula(start,"if("+side.Definition.Name+", "+edge(grids[1],false)+", "+edge(grids[0],false)+")");
            manager.SetFormula(end,"if("+side.Definition.Name+", "+edge(grids[1],true)+", "+edge(grids[0],true)+")");
            var current=grids[manager.CurrentType.AsInteger(side).Value];
            for(int i=0;i<masks.Length;i++)
            {
                double y=bottom+(manager.CurrentType.AsInteger(count).Value-i-1)*pitch;
                var line=doc.FamilyCreate.NewSymbolicCurve(Line.CreateBound(new XYZ(current.Left,y,z),new XYZ(current.Right,y,z)),sketch);generated.Add(line);
                manager.AssociateElementParameterToFamilyParameter(line.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM),masks[i]);
                doc.Regenerate();var curve=line.GeometryCurve;
                Dimension(doc,view,new XYZ(farX,y-Mm(1),z),new XYZ(current.Left,y-Mm(1),z),vertical.GetReference(),curve.GetEndPointReference(0),start);
                Dimension(doc,view,new XYZ(farX,y-Mm(2),z),new XYZ(current.Right,y-Mm(2),z),vertical.GetReference(),curve.GetEndPointReference(1),end);
                Dimension(doc,view,new XYZ(current.Right+Mm(2),farY,z),new XYZ(current.Right+Mm(2),y,z),horizontal.GetReference(),curve.Reference,levels[i]);
            }
            doc.Regenerate();
        }
        public static void Apply(Document doc,string folder,HashSet<int> lineFamilies)
        {
            var manager=doc.FamilyManager;var count=Find(manager,"Row Count");var width=Find(manager,"Width");var height=Find(manager,"Row Height");var side=Find(manager,"Right");var arrow=Find(manager,"L arrow");var position=Find(manager,"Leader Position");var bend=Find(manager,"Bend");
            var original=manager.CurrentType;var states=manager.Types.Cast<FamilyType>().Select(type=>new State{Type=type,Count=type.AsInteger(count).Value,Side=type.AsInteger(side).Value,Position=type.AsInteger(position).Value,Bend=type.AsInteger(bend).Value,Width=type.AsDouble(width).Value,Height=type.AsDouble(height).Value,Arrow=type.AsDouble(arrow).Value}).ToList();
            var log=new List<string>();var generated=new List<SymbolicCurve>();
            try
            {
                log.Add("ARV LayerFlag 1.14.1; diagnostic build; original family is not overwritten.");
                log.Add("Line-only nested families: "+string.Join(",",lineFamilies));
                FlagFamilyDiagnostics.Capture(doc,"Initial source",log);
                var grids=new Grid[2];manager.Set(position,3);manager.Set(bend,0);manager.Set(arrow,Mm(17.3));
                for(int s=0;s<2;s++)
                {
                    manager.Set(side,s);manager.Set(count,6);manager.Set(width,Mm(40));manager.Set(height,Mm(4));doc.Regenerate();
                    FlagFamilyDiagnostics.Capture(doc,"Side="+s+"; rows=6; width=40; height=4",log);
                    var baseGrid=Read(doc,6,Mm(40),Mm(4),lineFamilies);
                    manager.Set(width,Mm(50));doc.Regenerate();FlagFamilyDiagnostics.Capture(doc,"Width=50",log);var wide=Read(doc,6,Mm(50),Mm(4),lineFamilies);
                    baseGrid.LeftFactor=(wide.Left-baseGrid.Left)/Mm(10);baseGrid.RightFactor=(wide.Right-baseGrid.Right)/Mm(10);
                    if(!Near(baseGrid.LeftFactor,Math.Round(baseGrid.LeftFactor))||!Near(baseGrid.RightFactor,Math.Round(baseGrid.RightFactor)))throw new InvalidOperationException("Края сетки имеют неподдерживаемую зависимость от ширины.");
                    manager.Set(width,Mm(40));manager.Set(count,7);manager.Set(height,Mm(5));doc.Regenerate();FlagFamilyDiagnostics.Capture(doc,"Rows=7; height=5",log);var tall=Read(doc,7,Mm(40),Mm(5),lineFamilies);
                    if(!Near(tall.Bottom,baseGrid.Bottom)||!Near(tall.Left,baseGrid.Left)||!Near(tall.Z,baseGrid.Z))throw new InvalidOperationException("Основание сетки перемещается при смене числа/высоты строк.");
                    grids[s]=baseGrid;log.Add("Side="+s+" left="+Number(baseGrid.Left)+" right="+Number(baseGrid.Right)+" bottom="+Number(baseGrid.Bottom));
                }
                manager.Set(count,FamilyTextLayout.MaximumLines);manager.Set(width,Mm(40));manager.Set(height,Mm(4));doc.Regenerate();
                Hide(doc,Candidates(doc,Mm(40),lineFamilies,true));
                manager.Set(count,6);doc.Regenerate();
                var masks=Enumerable.Range(1,FamilyTextLayout.MaximumLines).Select(i=>Parameter(manager,FamilyTextLayout.LineParameter(i),SpecTypeId.Boolean.YesNo)).ToArray();
                foreach(var mask in masks)manager.Set(mask,1);
                Make(doc,grids,masks,generated);
                foreach(var type in states.Select(state=>state.Type))
                {
                    manager.CurrentType=type;
                    foreach(int s in new[]{0,1})foreach(int n in new[]{1,6})
                    {
                        manager.Set(side,s);manager.Set(count,n);manager.Set(width,Mm(60));manager.Set(height,Mm(5));
                        for(int i=0;i<masks.Length;i++)manager.Set(masks[i],i<n && i%2==0?1:0);
                        doc.Regenerate();
                        for(int k=0;k<generated.Count;k++)
                        {
                            int i=k;var curve=generated[k].GeometryCurve;var grid=grids[s];
                            double expectedX=grid.Left+grid.LeftFactor*Mm(20),expectedY=grid.Bottom+(n-i-1)*Mm(5);
                            if(!Near(curve.GetEndPoint(0).X,expectedX)||!Near(curve.GetEndPoint(1).X,grid.Right+grid.RightFactor*Mm(20))||!Near(curve.GetEndPoint(0).Y,expectedY)||!Near(curve.GetEndPoint(1).Y,expectedY))throw new InvalidOperationException("Новая сетка не подтвердила параметрические координаты.");
                            int expected=i<n && i%2==0?1:0;
                            if(generated[k].get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM).AsInteger()!=expected)throw new InvalidOperationException("Новая сетка не подтвердила скрытие промежуточной линии.");
                        }
                    }
                }
                foreach(var state in states)
                {
                    manager.CurrentType=state.Type;manager.Set(count,state.Count);manager.Set(side,state.Side);manager.Set(position,state.Position);manager.Set(bend,state.Bend);manager.Set(width,state.Width);manager.Set(height,state.Height);manager.Set(arrow,state.Arrow);
                    for(int i=0;i<masks.Length;i++)manager.Set(masks[i],i<state.Count?1:0);
                }
                manager.CurrentType=original;doc.Regenerate();log.Add("PASS: "+generated.Count+" parametric lines; both sides/counts/types; original values restored.");
            }
            catch(Autodesk.Revit.Exceptions.RegenerationFailedException ex){log.Add("REGENERATION ERROR: "+ex.Message);throw;}
            catch(Autodesk.Revit.Exceptions.OperationCanceledException){log.Add("CANCELLED");throw;}
            catch(Exception ex){log.Add("ERROR: "+ex);throw new InvalidOperationException("Не удалось подготовить сетку переносов семейства. Причина: "+ex.Message+"\nОтчёт: "+Path.Combine(folder,"Сетка_переносов.txt"),ex);}
            finally{File.WriteAllLines(Path.Combine(folder,"Сетка_переносов.txt"),log);}
        }
    }
}
