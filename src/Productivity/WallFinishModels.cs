using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
namespace ARV.Productivity
{
    [DataContract] public sealed class WallFinishRule
    {
        [DataMember] public string GroupKey="*";
        [DataMember] public string BaseKey="";
        [DataMember] public string FinishUid="";
        [DataMember] public bool Boundary=true;
        public string Key=>WallFinishOptions.RuleKey(GroupKey,BaseKey);
    }
    [DataContract] public sealed class WallFinishOptions
    {
        [DataMember] public int Version=2;
        [DataMember] public int Scope; // 0 project, 1 level, 2 selected, 3 active view
        [DataMember] public string Placement="Level";
        [DataMember] public bool AllRooms=true;
        [DataMember] public string LevelUid="";
        [DataMember] public bool ByRoomHeight=true;
        [DataMember] public double HeightMm=2700;
        [DataMember] public double OffsetMm;
        [DataMember] public bool Join=true;
        [DataMember] public bool RoomBounding;
        [DataMember] public bool ByThickness=true;
        [DataMember] public double MaxThicknessMm=100;
        [DataMember] public bool ByTypeParameter=true;
        [DataMember] public string TypeParameterKey="";
        [DataMember] public string TypeParameterName="Группа модели";
        [DataMember] public string TypeValueKey="";
        [DataMember] public bool GroupRooms=true;
        [DataMember] public string GroupParameterKey="";
        [DataMember] public string GroupParameterName="Отделка стен";
        [DataMember] public string RoomParameterKey="";
        [DataMember] public string RoomParameterName="Номер";
        [DataMember] public string WallParameterKey="";
        [DataMember] public string WallParameterName="ADSK_Группирование";
        [DataMember] public List<WallFinishRule> Rules=new List<WallFinishRule>();
        [OnDeserializing] private void Defaults(StreamingContext context)
        {
            Version=2;Placement="Level";Scope=0;AllRooms=true;ByRoomHeight=true;HeightMm=2700;Join=true;ByThickness=true;MaxThicknessMm=100;ByTypeParameter=true;GroupRooms=true;
            LevelUid="";TypeParameterKey="";TypeParameterName="Группа модели";TypeValueKey="";GroupParameterKey="";GroupParameterName="Отделка стен";
            RoomParameterKey="";RoomParameterName="Номер";WallParameterKey="";WallParameterName="ADSK_Группирование";Rules=new List<WallFinishRule>();
        }
        public static string RuleKey(string group,string basis)=>(group??"*")+"\u001f"+(basis??"");
        public void Validate()
        {
            if(!ByRoomHeight&&(double.IsNaN(HeightMm)||double.IsInfinity(HeightMm)||HeightMm<=0||HeightMm>100000))throw new ArgumentException("Высота: введите число больше 0 и не больше 100000 мм.");
            if(double.IsNaN(OffsetMm)||double.IsInfinity(OffsetMm)||OffsetMm < -10000||OffsetMm>100000)throw new ArgumentException("Смещение: допустимо от −10000 до 100000 мм.");
            if(ByThickness&&(double.IsNaN(MaxThicknessMm)||double.IsInfinity(MaxThicknessMm)||MaxThicknessMm<=0||MaxThicknessMm>10000))throw new ArgumentException("Толщина: введите число больше 0 и не больше 10000 мм.");
        }
        public static double Number(string text,string label)
        {
            double value;
            if(!double.TryParse((text??"").Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)||double.IsNaN(value)||double.IsInfinity(value))throw new ArgumentException(label+": введите число.");
            return value;
        }
        public static string Serialize(WallFinishOptions value)
        {using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(WallFinishOptions)).WriteObject(stream,value);return Encoding.UTF8.GetString(stream.ToArray());}}
        public static WallFinishOptions Deserialize(string json)
        {
            using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {var value=(WallFinishOptions)new DataContractJsonSerializer(typeof(WallFinishOptions)).ReadObject(stream);value.Rules=value.Rules??new List<WallFinishRule>();value.Validate();return value;}
        }
    }
    public static class RoomParameterPolicy
    {
        public static bool IsArchitectural(string group,string dataType,string name)
        {
            string title=(name??"").Trim();
            if(title.StartsWith("ВО_",StringComparison.OrdinalIgnoreCase)||new[]{"Категория","Уровень","IfcExportAs","Редактирует","Код стадии","Имя семейства","Имя типа","Изображение","Вариант конструкции"}.Contains(title,StringComparer.OrdinalIgnoreCase))return false;
            string technical=((group??"")+" "+(dataType??"")).ToLowerInvariant();
            if(new[]{"electrical","mechanical","energy","hvac","load","airflow","lighting","heat","cooling","piping","plumbing"}.Any(technical.Contains))return false;
            string label=(name??"").ToLowerInvariant();
            return !new[]{"нагруз","теплоприток","воздухообмен","теплопотер","охлажден","отоплен","освещенност"}.Any(label.Contains);
        }
    }
    public static class FinishPlacement
    {
        // Returns floor top / ceiling bottom. In slab mode floor bottom must touch slab top.
        public static double Elevation(string kind,string placement,double level,double roomBase,double roomTop,double slab,double thickness,double offset)
        {
            if(placement=="Level")return level+offset;
            if(placement=="Room")return kind=="Floor"?roomBase+offset:roomTop;
            return kind=="Floor"?slab+thickness:slab;
        }
        public static List<double[]> IntersectIntervals(IEnumerable<double[]> first,IEnumerable<double[]> second,double tolerance)
        {
            var values=(from a in first from b in second let lo=Math.Max(a[0],b[0]) let hi=Math.Min(a[1],b[1]) where hi-lo>tolerance orderby lo select new[]{lo,hi}).ToList();
            var result=new List<double[]>();foreach(var value in values){if(result.Count>0&&value[0]<=result[result.Count-1][1]+tolerance)result[result.Count-1][1]=Math.Max(result[result.Count-1][1],value[1]);else result.Add(value);}return result;
        }
    }
    [DataContract] public sealed class FinishSettingsSet
    {
        [DataMember] public Dictionary<string,WallFinishOptions> Variants=new Dictionary<string,WallFinishOptions>();
        public static WallFinishOptions Default(string kind)
        {
            var o=new WallFinishOptions();
            if(kind=="Plinth"){o.GroupParameterName="Тип плинтуса";o.ByRoomHeight=false;o.HeightMm=100;o.Join=false;o.TypeValueKey="S:Отделка плинтус";}
            if(kind=="Floor"||kind=="Ceiling")
            {
                o.ByRoomHeight=false;o.GroupParameterName=kind=="Floor"?"Отделка пола":"Отделка потолка";
                o.ByTypeParameter=false;if(kind=="Floor"){o.ByTypeParameter=true;o.TypeValueKey="S:Пол";}o.RoomParameterName="Номер";o.Placement=kind=="Floor"?"Slab":"Level";o.OffsetMm=kind=="Ceiling"?2700:0;
            }
            return o;
        }
        public WallFinishOptions Get(string key,string kind)
        {WallFinishOptions o;if(Variants==null)Variants=new Dictionary<string,WallFinishOptions>();if(!Variants.TryGetValue(key,out o)||o==null)Variants[key]=o=Default(kind);return o;}
        public static string Serialize(FinishSettingsSet value)
        {using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(FinishSettingsSet)).WriteObject(stream,value);return Encoding.UTF8.GetString(stream.ToArray());}}
        public static FinishSettingsSet Deserialize(string json)
        {using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json))){var value=(FinishSettingsSet)new DataContractJsonSerializer(typeof(FinishSettingsSet)).ReadObject(stream);value.Variants=value.Variants??new Dictionary<string,WallFinishOptions>();return value;}}
    }
    public sealed class WFChoice
    {
        public string Uid {get;set;}="";public string Name {get;set;}="";public override string ToString()=>Name;
    }
    public sealed class WFValue
    {public string Key {get;set;}="";public string Text {get;set;}="";}
    public sealed class WFParameter
    {public string Key {get;set;}="";public string Name {get;set;}="";public override string ToString()=>Name;}
    public sealed class WFWallType
    {
        public string Uid {get;set;}="";public string Name {get;set;}="";public double WidthMm {get;set;}
        public Dictionary<string,WFValue> Values {get;set;}=new Dictionary<string,WFValue>();
    }
    public sealed class WFRoom
    {
        public string Uid {get;set;}="";public string LevelUid {get;set;}="";
        public Dictionary<string,WFValue> Values {get;set;}=new Dictionary<string,WFValue>();public List<string> Bases {get;set;}=new List<string>();
    }
    public sealed class WallFinishCatalog
    {
        public List<WFChoice> Levels {get;set;}=new List<WFChoice>();
        public List<WFParameter> RoomParameters {get;set;}=new List<WFParameter>();
        public List<WFParameter> WallParameters {get;set;}=new List<WFParameter>();
        public List<WFParameter> TypeParameters {get;set;}=new List<WFParameter>();
        public List<WFWallType> WallTypes {get;set;}=new List<WFWallType>();
        public List<WFRoom> Rooms {get;set;}=new List<WFRoom>();
        public Dictionary<string,string> BaseNames {get;set;}=new Dictionary<string,string>();public List<string> Notices {get;set;}=new List<string>();
        public static WFParameter Parameter(IEnumerable<WFParameter> choices,string key,string name)
        {
            var found=choices.FirstOrDefault(p=>p.Key==key&&!string.IsNullOrEmpty(key));if(found!=null)return found;
            var matches=choices.Where(p=>p.Name==name).ToList();return matches.Count==1?matches[0]:null;
        }
        public static WFValue Value(Dictionary<string,WFValue> values,string key)
        {WFValue result;return key!=null&&values.TryGetValue(key,out result)?result:new WFValue{Key="M:",Text="— параметр отсутствует —"};}
        public IEnumerable<WFWallType> FinishTypes(WallFinishOptions o)
        {return WallTypes.Where(t=>!o.ByThickness||t.WidthMm<=o.MaxThicknessMm+1e-7).Where(t=>!o.ByTypeParameter||string.IsNullOrEmpty(o.TypeValueKey)||Value(t.Values,o.TypeParameterKey).Key==o.TypeValueKey);}
        public string Kind {get;set;}="Wall";
        public HashSet<string> SelectedRoomUids {get;set;}=new HashSet<string>();
        public HashSet<string> ActiveRoomUids {get;set;}=new HashSet<string>();
        public IEnumerable<WFRoom> SelectedRooms(WallFinishOptions o)
        {
            int scope=o.Scope==0&&!o.AllRooms?1:o.Scope;
            return Rooms.Where(r=>scope==0||scope==1&&r.LevelUid==o.LevelUid||scope==2&&(SelectedRoomUids.Count==0||SelectedRoomUids.Contains(r.Uid))||scope==3&&ActiveRoomUids.Contains(r.Uid));
        }
        public static string GroupKey(WFRoom room,WallFinishOptions o)=>o.GroupRooms?Value(room.Values,o.GroupParameterKey).Key:"*";
    }
    public sealed class WallFinishRow
    {
        public string GroupKey {get;set;}="*";public string GroupLabel {get;set;}="";public string BaseKey {get;set;}="";public string BaseName {get;set;}="";
        public string SelectedTypeUid {get;set;}="";public bool Boundary {get;set;}=true;public List<WFChoice> FinishChoices {get;set;}=new List<WFChoice>();
        public WallFinishRule Rule()=>new WallFinishRule{GroupKey=GroupKey,BaseKey=BaseKey,FinishUid=SelectedTypeUid??"",Boundary=Boundary};
    }
}
