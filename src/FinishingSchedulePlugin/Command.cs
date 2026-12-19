using ARV.Common;
#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FinishingSchedulePlugin
{
    [Transaction(TransactionMode.Manual)]
    public class Command : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (!ARV.Common.RevitSupport.TryProject(commandData, out UIDocument uiDoc, out Document doc)) return Result.Cancelled;

            MainWindow window=null;
            try
            {
                window = new MainWindow(uiDoc);
                window.ShowDialog();

                if (window.IsCancelled)
                {
                    return window.SettingsSaved?Result.Succeeded:Result.Cancelled;
                }

                double factor = window.Factor;
                string wallGroupFilter = window.WallGroupFilter;
                string ceilingGroupFilter = window.CeilingGroupFilter;

                string summary;
                using (Transaction tx = new Transaction(doc, "Ведомость чистовой отделки"))
                {
                    tx.Start();
                    summary = ProcessRooms(doc, wallGroupFilter, ceilingGroupFilter, window.PlinthGroupFilter, factor);
                    ARV.Common.RevitSupport.Commit(tx);
                }

                TaskDialog.Show("ВО_Чистовая отделка", summary);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                if(window?.SettingsSaved==true){TaskDialog.Show("ВО_Чистовая отделка","Расчёт не выполнен: "+ex.Message+"\nСохранённые настройки оставлены в проекте.");return Result.Succeeded;}
                message = ex.Message;
                return Result.Failed;
            }
        }

        private string ProcessRooms(Document doc, string wallGroupFilter, string ceilingGroupFilter, string plinthGroupFilter, double factor)
        {
            var rooms = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Rooms)
                .WhereElementIsNotElementType()
                .ToList();

            if (rooms.Count == 0)
            {
                throw new InvalidOperationException("В проекте не найдено помещений.");
            }

            RoomFinishFlag.Ensure(doc, "ВО_Чистовая");

            // Build per-run indexes; no cache survives changes to the model between commands.
            var types = new FinishTypeCache(doc);
            var allWalls = wallGroupFilter == "Нет" && plinthGroupFilter == "Нет" ? new List<Element>() :
                new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Walls).WhereElementIsNotElementType().ToList();
            var allCeilings = ceilingGroupFilter == "Нет" ? new List<Element>() :
                new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Ceilings).WhereElementIsNotElementType().ToList();
            var walls = GetFilteredElements(allWalls, wallGroupFilter, types);
            var ceilings = GetFilteredElements(allCeilings, ceilingGroupFilter, types);
            var plinths = GetFilteredElements(allWalls, plinthGroupFilter, types);
            var wallsByRoom = IndexByRoom(walls);
            var ceilingsByRoom = IndexByRoom(ceilings);
            var plinthsByRoom = wallGroupFilter == plinthGroupFilter ? wallsByRoom : IndexByRoom(plinths);
            var wallAreasByRoom = new Dictionary<string,List<MaterialArea>>(StringComparer.Ordinal);
            var ceilingAreasByRoom = new Dictionary<string,List<MaterialArea>>(StringComparer.Ordinal);
            var skirtingByRoom = new Dictionary<string,SkirtingSummary>(StringComparer.Ordinal);

            int processedRoomsCount = 0;
            Dictionary<string, RoomGroupData> roomGroups = new Dictionary<string, RoomGroupData>();

            foreach (Element roomElem in rooms)
            {
                Room room = roomElem as Room;
                if (room == null)
                    continue;


                Parameter roomNumberParam = room.LookupParameter("Номер") ?? room.LookupParameter("Number");
                if (roomNumberParam == null) { RoomFinishFlag.Set(room, "ВО_Чистовая", false); continue; }

                string roomNumber = ARV.Common.RevitSupport.Text(roomNumberParam);
                if (string.IsNullOrEmpty(roomNumber)) { RoomFinishFlag.Set(room, "ВО_Чистовая", false); continue; }

                if(plinthGroupFilter != "Нет") UpdateSkirting(room, plinthsByRoom, skirtingByRoom, types, factor);

                var wallMaterials = MaterialsForRoom(wallsByRoom, wallAreasByRoom, roomNumber, types, factor);
                var ceilingMaterials = MaterialsForRoom(ceilingsByRoom, ceilingAreasByRoom, roomNumber, types, factor);

                SetRoomParameterWithAreas(room, "ВО_Стены_Финишная_Материал", "ВО_Стены_Финишная_Площадь", wallMaterials, false);
                SetRoomParameterWithAreas(room, "ВО_Потолки_Материал", "ВО_Потолки_Площадь", ceilingMaterials, false);

                Parameter skirtingParam = room.LookupParameter("Тип плинтуса");
                string skirtingValue = skirtingParam != null ? ARV.Common.RevitSupport.Text(skirtingParam) : "";

                RoomFinishFlag.Set(room, "ВО_Чистовая", wallMaterials.Count > 0 || ceilingMaterials.Count > 0 || !string.IsNullOrWhiteSpace(skirtingValue));

                // 🔧 Ключ группировки формируется из отсортированных списков
                string ceilingKey = ceilingMaterials.Count > 0 ? string.Join(";", ceilingMaterials.Select(m => m.MaterialName)) : "";
                string wallKey = wallMaterials.Count > 0 ? string.Join(";", wallMaterials.Select(m => m.MaterialName)) : "";
                string groupKey = $"{ceilingKey}|{wallKey}|{skirtingValue}";

                if (!roomGroups.ContainsKey(groupKey))
                {
                    roomGroups[groupKey] = new RoomGroupData();
                }
                roomGroups[groupKey].Rooms.Add(room);
                roomGroups[groupKey].RoomNumbers.Add(roomNumber);

                foreach (var wallMat in wallMaterials)
                {
                    if (!roomGroups[groupKey].WallAreas.ContainsKey(wallMat.MaterialName))
                    {
                        roomGroups[groupKey].WallAreas[wallMat.MaterialName] = 0;
                        roomGroups[groupKey].WallOrder.Add(wallMat.MaterialName);
                    }
                    roomGroups[groupKey].WallAreas[wallMat.MaterialName] += wallMat.Area;
                }

                foreach (var ceilingMat in ceilingMaterials)
                {
                    if (!roomGroups[groupKey].CeilingAreas.ContainsKey(ceilingMat.MaterialName))
                    {
                        roomGroups[groupKey].CeilingAreas[ceilingMat.MaterialName] = 0;
                        roomGroups[groupKey].CeilingOrder.Add(ceilingMat.MaterialName);
                    }
                    roomGroups[groupKey].CeilingAreas[ceilingMat.MaterialName] += ceilingMat.Area;
                }

                processedRoomsCount++;
            }

            foreach (var group in roomGroups)
            {
                group.Value.RoomNumbers.Sort();
                string roomNumbersString = string.Join(", ", group.Value.RoomNumbers);

                string wallAreas = FormatAreaListOrdered(group.Value.WallAreas, group.Value.WallOrder);
                string ceilingAreas = FormatAreaListOrdered(group.Value.CeilingAreas, group.Value.CeilingOrder);
                foreach (Room room in group.Value.Rooms)
                {
                    ARV.Common.RevitSupport.SetText(room, "ВО_СписокНомеровСтены", string.IsNullOrEmpty(group.Key) ? "" : roomNumbersString);
                    ARV.Common.RevitSupport.SetText(room, "ВО_Стены_Финишная_Площадь", wallAreas);
                    ARV.Common.RevitSupport.SetText(room, "ВО_Потолки_Площадь", ceilingAreas);
                }
            }

            return $"Обработано помещений: {processedRoomsCount}\n" +
                                         $"Стен найдено: {walls.Count}\n" +
                                         $"Потолков найдено: {ceilings.Count}\n" +
                                         $"Плинтусов найдено: {plinths.Count}\n" +
                                         $"Групп помещений: {roomGroups.Count}\n" +
                                         $"Коэффициент запаса: {factor}%";
        }

        private sealed class FinishTypeData
        {
            internal ElementType Type;
            internal string Group;
            private bool descriptionRead;
            private string description;
            internal string Description
            {
                get
                {
                    if(!descriptionRead){description=ARV.Common.RevitSupport.Text(Type.LookupParameter("ВО_Описание"));descriptionRead=true;}
                    return description;
                }
            }
        }
        private sealed class FinishTypeCache
        {
            private readonly Document document;
            private readonly Dictionary<ArvId,FinishTypeData> entries=new Dictionary<ArvId,FinishTypeData>();
            internal FinishTypeCache(Document doc){document=doc;}
            internal FinishTypeData Get(Element element)
            {
                var id=element.GetTypeId();if(id==ElementId.InvalidElementId)return null;
                FinishTypeData value;
                if(entries.TryGetValue(id.GetIdValue(),out value))return value;
                var type=document.GetElement(id) as ElementType;
                if(type==null)value=null;
                else
                {
                    var group=type.LookupParameter("Группа модели")??type.LookupParameter("Группа")??type.LookupParameter("Model Group");
                    value=new FinishTypeData{Type=type,Group=group==null?null:ARV.Common.RevitSupport.Text(group)};
                }
                entries.Add(id.GetIdValue(),value);return value;
            }
        }
        private static List<Element> GetFilteredElements(List<Element> elements,string groupFilter,FinishTypeCache types)
        {
            if(groupFilter=="Нет")return new List<Element>();
            return elements.Where(e=>{var type=types.Get(e);return type!=null&&type.Group!=null&&type.Group==groupFilter;}).ToList();
        }
        private static Dictionary<string,List<Element>> IndexByRoom(List<Element> elements)
        {
            var index=new Dictionary<string,List<Element>>(StringComparer.Ordinal);
            foreach(var element in elements)
            {
                var parameter=element.LookupParameter("ADSK_Группирование");if(parameter==null)continue;
                string key=ARV.Common.RevitSupport.Text(parameter);List<Element> bucket;
                if(!index.TryGetValue(key,out bucket)){bucket=new List<Element>();index.Add(key,bucket);}
                bucket.Add(element);
            }
            return index;
        }
        private static List<MaterialArea> MaterialsForRoom(Dictionary<string,List<Element>> index,
            Dictionary<string,List<MaterialArea>> cache,string number,FinishTypeCache types,double factor)
        {
            List<MaterialArea> result;if(cache.TryGetValue(number,out result))return result;
            var unique=new Dictionary<string,double>();List<Element> elements;
            double coefficient=1+factor/100;
            if(index.TryGetValue(number,out elements))
                foreach(var element in elements)
                {
                    var type=types.Get(element);string description=type?.Description;
                    if(string.IsNullOrEmpty(description))continue;
                    var parameter=element.LookupParameter("Площадь")??element.LookupParameter("Area");
                    double area=(parameter==null?0:parameter.AsDouble())*coefficient;
                    double previous;unique.TryGetValue(description,out previous);unique[description]=previous+area;
                }
            result=unique.Select(p=>new MaterialArea{MaterialName=p.Key,Area=p.Value}).OrderBy(m=>m.MaterialName).ToList();
            cache.Add(number,result);return result;
        }
        private void UpdateSkirting(Room room,Dictionary<string,List<Element>> index,
            Dictionary<string,SkirtingSummary> cache,FinishTypeCache types,double factor)
        {
            string number=room.Number;SkirtingSummary summary;
            if(number==null)summary=SkirtingSummary.Calculate(new SkirtingItem[0],factor);
            else if(!cache.TryGetValue(number,out summary))
            {
                List<Element> matches;var items=new List<SkirtingItem>();
                if(index.TryGetValue(number,out matches))
                    foreach(var element in matches)
                    {
                        var length=element.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH);
                        if(length==null||length.StorageType!=StorageType.Double)throw new InvalidOperationException("Не найдена длина плинтуса "+element.Id);
                        var type=types.Get(element);string description=type?.Description;
                        if(string.IsNullOrWhiteSpace(description))throw new InvalidOperationException("У типа плинтуса «"+type?.Type.Name+"» не заполнен ВО_Описание.");
                        items.Add(new SkirtingItem{Description=description,Length=length.AsDouble()});
                    }
                summary=SkirtingSummary.Calculate(items,factor);cache.Add(number,summary);
            }
            // Still validate and write each room, including zero matches and duplicate room numbers.
            ARV.Common.RevitSupport.SetNumber(room,"ADSK_Длина плинтуса",summary.Length);
            ARV.Common.RevitSupport.SetText(room,"Тип плинтуса",summary.Description);
        }

        private void SetRoomParameterWithAreas(Room room, string materialParamName, string areaParamName, List<MaterialArea> materials, bool writeAreas = true)
        {
            string materialValue = "";
            string areaValue = "";

            for (int i = 0; i < materials.Count; i++)
            {
                if (i > 0)
                {
                    materialValue += "\r\n";
                    if(writeAreas) areaValue += "\r\n";
                }
                materialValue += $"{i + 1}. {materials[i].MaterialName}";

                if(writeAreas)
                {
                    double areaInM2 = UnitUtils.ConvertFromInternalUnits(materials[i].Area, UnitTypeId.SquareMeters);
                    areaValue += $"{areaInM2:F2}";
                }
            }

            ARV.Common.RevitSupport.SetText(room, materialParamName, materialValue);
            if(writeAreas) ARV.Common.RevitSupport.SetText(room, areaParamName, areaValue);
        }

        private string FormatAreaListOrdered(Dictionary<string, double> areas, List<string> order)
        {
            if (areas.Count == 0)
                return "";

            string result = "";
            int index = 1;
            foreach (var materialName in order)
            {
                if (areas.ContainsKey(materialName))
                {
                    if (index > 1)
                        result += "\r\n";
                    double areaInM2 = UnitUtils.ConvertFromInternalUnits(areas[materialName], UnitTypeId.SquareMeters);
                    result += $"{areaInM2:F2}";
                    index++;
                }
            }
            return result;
        }
    }

    public class RoomGroupData
    {
        public List<Room> Rooms { get; set; } = new List<Room>();
        public List<string> RoomNumbers { get; set; } = new List<string>();
        public Dictionary<string, double> WallAreas { get; set; } = new Dictionary<string, double>();
        public Dictionary<string, double> CeilingAreas { get; set; } = new Dictionary<string, double>();
        public List<string> WallOrder { get; set; } = new List<string>();
        public List<string> CeilingOrder { get; set; } = new List<string>();
    }

    public class MaterialArea
    {
        public string MaterialName { get; set; }
        public double Area { get; set; }
    }
}
