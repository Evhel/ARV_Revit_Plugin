using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    // Снимок только отдельной копии RFA: никаких записей в проект или исходный файл.
    internal static class FlagFamilyDiagnostics
    {
        public static List<Element> Elements(Document doc)
        {
            var result=new List<Element>();var seen=new HashSet<int>();
            var queue=new Queue<Element>(new FilteredElementCollector(doc).WhereElementIsNotElementType().ToList());
            while(queue.Count>0)
            {
                var element=queue.Dequeue();if(element==null||!seen.Add(element.Id.IntegerValue))continue;result.Add(element);
                IEnumerable<ElementId> members=new ElementId[0];
                var group=element as Group;var array=element as BaseArray;var instance=element as FamilyInstance;
                if(group!=null)members=group.GetMemberIds();
                else if(array!=null)members=array.GetOriginalMemberIds().Concat(array.GetCopiedMemberIds());
                else if(instance!=null)members=instance.GetSubComponentIds();
                foreach(var id in members)queue.Enqueue(doc.GetElement(id));
            }
            return result;
        }
        private static string Mm(double value)=>UnitUtils.ConvertFromInternalUnits(value,UnitTypeId.Millimeters).ToString("0.######",CultureInfo.InvariantCulture);
        private static string Point(XYZ point)=>"("+Mm(point.X)+", "+Mm(point.Y)+", "+Mm(point.Z)+") mm";
        private static void Geometry(GeometryElement geometry,Transform transform,List<string> log,int depth=0)
        {
            if(geometry==null){log.Add("  Geometry: null");return;}
            if(depth>8){log.Add("  Geometry nesting limit reached");return;}
            foreach(var item in geometry)
            {
                var curve=item as Curve;var instance=item as GeometryInstance;var polyline=item as PolyLine;
                if(curve!=null)
                {
                    log.Add("  "+curve.GetType().Name+" "+(curve.IsBound?Point(transform.OfPoint(curve.GetEndPoint(0)))+" -> "+Point(transform.OfPoint(curve.GetEndPoint(1)))+"; length="+Mm(curve.Length)+" mm":"unbound"));
                }
                else if(instance!=null)using(var symbol=instance.GetSymbolGeometry())Geometry(symbol,transform.Multiply(instance.Transform),log,depth+1);
                else if(polyline!=null)log.Add("  PolyLine "+string.Join(" -> ",polyline.GetCoordinates().Select(p=>Point(transform.OfPoint(p)))));
                else log.Add("  Geometry object: "+item.GetType().Name);
            }
        }
        public static void Capture(Document doc,string stage,ICollection<string> destination)
        {
            destination.Add("--- "+stage+"; coordinates in family document, mm ---");
            var parameters=doc.FamilyManager.Parameters.Cast<FamilyParameter>().ToList();
            var type=doc.FamilyManager.CurrentType;destination.Add("Current type: "+type?.Name);
            foreach(var parameter in parameters)
            {
                string value=parameter.StorageType==StorageType.Double?type.AsDouble(parameter)?.ToString("R",CultureInfo.InvariantCulture):parameter.StorageType==StorageType.Integer?type.AsInteger(parameter)?.ToString():parameter.StorageType==StorageType.String?type.AsString(parameter):"(other)";
                destination.Add("Parameter "+parameter.Definition.Name+"; value="+value+"; formula="+(parameter.Formula??"(none)"));
            }
            var elements=Elements(doc);destination.Add("Elements including group/array/subcomponents: "+elements.Count);
            foreach(var element in elements.OrderBy(e=>e.Id.IntegerValue))
            {
                if(!(element is CurveElement) && !(element is FamilyInstance) && !(element is Group) && !(element is BaseArray) && !(element is TextElement) && !(element is View))continue;
                try
                {
                    destination.Add("Element "+element.Id+" "+element.GetType().Name+"; name="+element.Name+"; group="+element.GroupId+"; category="+element.Category?.Name);
                    var instance=element as FamilyInstance;var curve=element as CurveElement;var array=element as BaseArray;var group=element as Group;var view=element as View;
                    if(instance!=null)destination.Add("  Family="+instance.Symbol.Family.Name+"; type="+instance.Symbol.Name+"; parent="+instance.SuperComponent?.Id);
                    if(group!=null)destination.Add("  Group members: "+string.Join(",",group.GetMemberIds()));
                    if(array!=null)destination.Add("  Array label="+array.Label?.Definition.Name+"; originals="+string.Join(",",array.GetOriginalMemberIds())+"; copies="+string.Join(",",array.GetCopiedMemberIds()));
                    if(view!=null){destination.Add("  View basis: right="+view.RightDirection+"; up="+view.UpDirection+"; direction="+view.ViewDirection);continue;}
                    var visible=element.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM);
                    destination.Add("  Visible="+(visible==null?"(no parameter)":visible.AsInteger().ToString())+"; bound to="+(visible==null?null:doc.FamilyManager.GetAssociatedFamilyParameter(visible)?.Definition.Name));
                    if(curve!=null)
                    {
                        var c=curve.GeometryCurve;destination.Add("  Curve "+c.GetType().Name+" "+(c.IsBound?Point(c.GetEndPoint(0))+" -> "+Point(c.GetEndPoint(1))+"; length="+Mm(c.Length)+" mm":"unbound"));
                    }
                    else if(instance!=null || group!=null)
                    {
                        var lines=new List<string>();
                        using(var options=new Options{IncludeNonVisibleObjects=true,ComputeReferences=false})
                        {
                            if(instance!=null)using(var geometry=instance.GetOriginalGeometry(options))Geometry(geometry,instance.GetTransform(),lines);
                            else using(var geometry=element.get_Geometry(options))Geometry(geometry,Transform.Identity,lines);
                        }
                        foreach(var line in lines)destination.Add(line);
                    }
                }
                catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
                catch(Autodesk.Revit.Exceptions.OperationCanceledException){throw;}
                catch(Exception ex){destination.Add("  READ ERROR: "+ex.GetType().Name+": "+ex.Message);}
            }
        }
    }
}
