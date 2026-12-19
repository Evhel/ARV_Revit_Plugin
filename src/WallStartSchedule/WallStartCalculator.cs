#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using ARV.Common;

namespace WallStartSchedule
{
    public class WallStartCalculator
    {
        private readonly Document doc;
        public WallStartCalculator(Document document) { doc = document; }
        private static string MaterialParameter(int column) => $"ВО_Стены_Черновая_{column}_Материал";
        private static string AreaParameter(int column) => $"ВО_Стены_Черновая_{column}_Площадь";
        private const string ListParameter = "ВО_СписокНомеровСтены_Черновая";

        public CalculateResult CalculateAndWrite(Dictionary<int, ElementId> selectedTypes, double areaCoefficient)
        {
            try
            {
                if (selectedTypes.Count == 0 || selectedTypes.Keys.Any(k => k < 1 || k > 5)) throw new InvalidOperationException("Выберите типы отделки для колонок 1–5.");
                if (!Algorithms.TryNumber(areaCoefficient.ToString(System.Globalization.CultureInfo.InvariantCulture), out double coefficient) || coefficient < 0 || coefficient > 100)
                    throw new InvalidOperationException("Коэффициент должен быть от 0 до 100.");
                if (selectedTypes.Values.Select(id => id.GetIdValue()).Distinct().Count() != selectedTypes.Count)
                    throw new InvalidOperationException("Один тип стены нельзя выбрать для нескольких колонок.");
                var rooms = new FilteredElementCollector(doc).OfClass(typeof(SpatialElement)).OfType<Room>()
                    .Where(r => r.Area > 0 && !string.IsNullOrWhiteSpace(r.Number)).ToList();
                if (rooms.Count == 0) throw new InvalidOperationException("Нет размещённых помещений с площадью и номером.");
                var duplicates = rooms.GroupBy(r => r.Number).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                if (duplicates.Count > 0) throw new InvalidOperationException("Неоднозначные номера помещений: " + string.Join(", ", duplicates) + ". ADSK_Группирование не позволяет однозначно сопоставить стены.");
                foreach (var room in rooms)
                {
                    RevitSupport.Require(room, ListParameter, StorageType.String);
                    for (int column = 1; column <= 5; column++)
                    {
                        RevitSupport.Require(room, MaterialParameter(column), StorageType.String);
                        RevitSupport.Require(room, AreaParameter(column), StorageType.Double);
                    }
                }
                var walls = new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().ToList();
                var selectedIds = new HashSet<ArvId>(selectedTypes.Values.Select(id => id.GetIdValue()));
                int filteredCount=0;
                var byRoom=new Dictionary<string,Dictionary<ArvId,List<Wall>>>(StringComparer.Ordinal);
                foreach(var wall in walls)
                {
                    ArvId typeId=wall.GetTypeId().GetIdValue();if(!selectedIds.Contains(typeId))continue;
                    filteredCount++;
                    string number=RevitSupport.Text(wall.LookupParameter("ADSK_Группирование"));
                    Dictionary<ArvId,List<Wall>> types;List<Wall> bucket;
                    if(!byRoom.TryGetValue(number,out types)){types=new Dictionary<ArvId,List<Wall>>();byRoom.Add(number,types);}
                    if(!types.TryGetValue(typeId,out bucket)){bucket=new List<Wall>();types.Add(typeId,bucket);}
                    bucket.Add(wall);
                }
                var descriptions=new Dictionary<ArvId,string>();
                var groupRooms = new Dictionary<string, List<Room>>();
                using (var transaction = new Transaction(doc, "Черновая отделка стен"))
                {
                    transaction.Start();
                    RoomFinishFlag.Ensure(doc, "ВО_Черновая");
                    foreach (var room in rooms)
                    {
                        Dictionary<ArvId,List<Wall>> roomWalls;byRoom.TryGetValue(room.Number,out roomWalls);
                        var present = new List<int>();
                        for(int column=1;column<=5;column++)
                        {
                            string description="";double area=0;ElementId typeId;List<Wall> matches;
                            if(selectedTypes.TryGetValue(column,out typeId)&&roomWalls!=null&&roomWalls.TryGetValue(typeId.GetIdValue(),out matches))
                            {
                                present.Add(column);
                                if(!descriptions.TryGetValue(typeId.GetIdValue(),out description))
                                {
                                    var type=doc.GetElement(typeId);description=RevitSupport.Text(type.LookupParameter("ВО_Описание"));
                                    if(string.IsNullOrWhiteSpace(description))throw new InvalidOperationException("У типа «"+type.Name+"» не заполнен ВО_Описание.");
                                    descriptions.Add(typeId.GetIdValue(),description);
                                }
                                foreach(var wall in matches)
                                {
                                    var parameter=wall.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
                                    if(parameter==null||parameter.StorageType!=StorageType.Double)throw new InvalidOperationException("Не найдена площадь стены "+wall.Id);
                                    area+=parameter.AsDouble();
                                }
                                area*=1+coefficient/100.0;
                            }
                            // Write final values once; unchanged reruns no longer clear and refill outputs.
                            RevitSupport.SetText(room,MaterialParameter(column),description);
                            RevitSupport.SetNumber(room,AreaParameter(column),area);
                        }
                        RoomFinishFlag.Set(room, "ВО_Черновая", present.Count > 0);
                        string key = string.Join(",", present);
                        if (!groupRooms.ContainsKey(key)) groupRooms[key] = new List<Room>();
                        groupRooms[key].Add(room);
                    }
                    foreach (var group in groupRooms)
                    {
                        string numbers = group.Key.Length == 0 ? "" : string.Join(", ", group.Value.Select(r => r.Number).OrderBy(n => n, Algorithms.NameComparer));
                        foreach (var room in group.Value) RevitSupport.SetText(room, ListParameter, numbers);
                    }
                    RevitSupport.Commit(transaction);
                }
                return new CalculateResult { Success = true, RoomsCount = rooms.Count, TotalWallsCount = walls.Count, FilteredWallsCount = filteredCount };
            }
            catch (Exception ex) { return new CalculateResult { Success = false, ErrorMessage = ex.Message }; }
        }
    }
    public class CalculateResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public int RoomsCount { get; set; }
        public int TotalWallsCount { get; set; }
        public int FilteredWallsCount { get; set; }
    }
}
