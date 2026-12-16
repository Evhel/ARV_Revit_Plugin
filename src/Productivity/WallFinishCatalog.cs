#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.ExtensibleStorage;
using ARV.Common;
namespace ARV.Productivity
{
    internal static class WallFinishProjectSettings
    {
        private static readonly Guid Id=new Guid("bac31782-e3d6-443e-a7f8-a96be3571ea2");
        internal static FinishSettingsSet Read(Document doc)
        {
            var schema=Schema.Lookup(Id);var result=new FinishSettingsSet();
            if(schema!=null){var entity=doc.ProjectInformation.GetEntity(schema);if(entity.IsValid())return FinishSettingsSet.Deserialize(entity.Get<string>(schema.GetField("Json")));}
            var old=Schema.Lookup(new Guid("c0e9b82e-c337-4161-bff5-4c495aee8f16"));
            if(old!=null){var entity=doc.ProjectInformation.GetEntity(old);if(entity.IsValid())result.Variants["Wall.Clean"]=WallFinishOptions.Deserialize(entity.Get<string>(old.GetField("Json")));}
            return result;
        }
        internal static void Save(Document doc,FinishSettingsSet options)
        {
            foreach(var value in options.Variants.Values)value.Validate();
            using(var transaction=new Transaction(doc,"ARV — сохранить настройки отделки"))
            {
                transaction.Start();var schema=Schema.Lookup(Id);
                if(schema==null){var b=new SchemaBuilder(Id);b.SetSchemaName("ARV_FinishSettings_v2");b.SetReadAccessLevel(AccessLevel.Public);b.SetWriteAccessLevel(AccessLevel.Public);b.AddSimpleField("Json",typeof(string));schema=b.Finish();}
                var entity=new Entity(schema);entity.Set(schema.GetField("Json"),FinishSettingsSet.Serialize(options));doc.ProjectInformation.SetEntity(entity);RevitSupport.Commit(transaction);
            }
        }
    }
    internal static class WallFinishParameters
    {
        internal static string Key(Parameter p)=>p.IsShared?"g:"+p.GUID.ToString("D"):"i:"+p.Id.GetIdValue().ToString(CultureInfo.InvariantCulture);
        internal static Parameter Find(Element element,string key,string name)
        {
            if(element==null)return null;Guid guid;ArvId id;
            if(!string.IsNullOrEmpty(key)&&key.StartsWith("g:")&&Guid.TryParse(key.Substring(2),out guid))return element.get_Parameter(guid);
            if(!string.IsNullOrEmpty(key)&&key.StartsWith("i:")&&ArvId.TryParse(key.Substring(2),out id))return element.Parameters.Cast<Parameter>().FirstOrDefault(p=>p.Id.GetIdValue()==id);
            var matches=element.GetParameters(name??"");return matches.Count==1?matches[0]:null;
        }
        internal static WFValue Read(Parameter p)
        {
            if(p==null)return new WFValue{Key="M:",Text="— параметр отсутствует —"};string key,text;
            switch(p.StorageType)
            {
                case StorageType.String:text=p.AsString()??"";key="S:"+text;break;
                case StorageType.Integer:key="I:"+p.AsInteger();text=p.AsValueString()??p.AsInteger().ToString(CultureInfo.CurrentCulture);break;
                case StorageType.Double:key="D:"+p.AsDouble().ToString("R",CultureInfo.InvariantCulture);text=p.AsValueString()??p.AsDouble().ToString(CultureInfo.CurrentCulture);break;
                case StorageType.ElementId:
                    var id=p.AsElementId();key="E:"+id.GetIdValue();var target=id.GetIdValue()>0?p.Element.Document.GetElement(id):null;text=target?.Name??p.AsValueString()??id.ToString();break;
                default:key="N:";text="";break;
            }
            return new WFValue{Key=key,Text=string.IsNullOrWhiteSpace(text)?"— пустое значение —":text};
        }
        internal static void Copy(Room room,Element finish,WallFinishOptions o)
        {
            if(string.IsNullOrWhiteSpace(o.WallParameterName))return;
            var source=Find(room,o.RoomParameterKey,o.RoomParameterName);
            // An empty source does not erase defaults or block creation of any finish category.
            if(source==null||!source.HasValue||source.StorageType==StorageType.String&&string.IsNullOrWhiteSpace(source.AsString())||source.StorageType==StorageType.ElementId&&source.AsElementId()==ElementId.InvalidElementId)return;
            var target=Find(finish,o.WallParameterKey,o.WallParameterName);
            if(target==null||target.IsReadOnly)throw new InvalidOperationException("Параметр отделки «"+o.WallParameterName+"» отсутствует или недоступен для записи.");
            string text=source.StorageType==StorageType.String?source.AsString()??"":source.AsValueString()??Read(source).Text;bool ok;
            switch(target.StorageType)
            {
                case StorageType.String:ok=target.AsString()==text||target.Set(text);break;
                case StorageType.Integer:
                    int integer;if(source.StorageType==StorageType.Integer)integer=source.AsInteger();else if(!int.TryParse(text,out integer))throw new InvalidOperationException("Для параметра отделки требуется целое число.");ok=target.AsInteger()==integer||target.Set(integer);break;
                case StorageType.Double:
                    double value;
                    if(source.StorageType==StorageType.Double){if(!source.Definition.GetDataType().Equals(target.Definition.GetDataType()))throw new InvalidOperationException("Единицы параметров помещения и стены несовместимы.");value=source.AsDouble();}
                    else if(target.Definition.GetDataType().Equals(SpecTypeId.Number))value=WallFinishOptions.Number(text,"Значение параметра");
                    else if(!UnitFormatUtils.TryParse(room.Document.GetUnits(),target.Definition.GetDataType(),text,out value))throw new InvalidOperationException("Значение не соответствует единицам параметра отделки.");
                    ok=Math.Abs(target.AsDouble()-value)<1e-9||target.Set(value);break;
                case StorageType.ElementId:
                    if(source.StorageType!=StorageType.ElementId)throw new InvalidOperationException("Параметру стены требуется ссылка на элемент.");ok=target.AsElementId()==source.AsElementId()||target.Set(source.AsElementId());break;
                default:throw new InvalidOperationException("Неподдерживаемый тип параметра отделки.");
            }
            if(!ok)throw new InvalidOperationException("Не удалось записать параметр отделки «"+o.WallParameterName+"».");
        }
    }
    internal static class WallFinishCatalogBuilder
    {
        internal static WallFinishCatalog Build(Document doc,string kind)
        {
            var result=new WallFinishCatalog{Kind=kind};result.Levels=new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(x=>x.Elevation).Select(x=>new WFChoice{Uid=x.UniqueId,Name=x.Name}).ToList();
            var rooms=new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().Cast<Room>().Where(x=>x.Area>1e-9&&x.Location!=null).ToList();
            var rp=new Dictionary<string,WFParameter>();var tp=new Dictionary<string,WFParameter>();var wp=new Dictionary<string,WFParameter>();
            foreach(var room in rooms)
            {
                var info=new WFRoom{Uid=room.UniqueId,LevelUid=doc.GetElement(room.LevelId)?.UniqueId??""};ReadParameters(room,rp,info.Values,false,true);
                if(kind=="Wall")using(var options=new SpatialElementBoundaryOptions{SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish})
                {
                    var loops=room.GetBoundarySegments(options);if(loops!=null)foreach(var segment in loops.SelectMany(x=>x))
                    {Element basis;string key,name;ResolveBoundary(doc,segment,out basis,out key,out name);if(!info.Bases.Contains(key))info.Bases.Add(key);result.BaseNames[key]=name;}
                }
                if(kind!="Wall")info.Bases=new List<string>{"*"};result.Rooms.Add(info);
            }
            IEnumerable<Element> types=kind=="Wall"||kind=="Plinth"
                ?new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().Where(t=>t.Kind==WallKind.Basic).Cast<Element>()
                :new FilteredElementCollector(doc).OfClass(kind=="Floor"?typeof(FloorType):typeof(CeilingType)).Cast<Element>();
            foreach(var type in types.OrderBy(t=>t.Name))
            {
                double width=type is WallType wall?wall.Width:((HostObjAttributes)type).GetCompoundStructure()?.GetWidth()??0;
                var info=new WFWallType{Uid=type.UniqueId,Name=type.Name,WidthMm=width*304.8};ReadParameters(type,tp,info.Values,false);result.WallTypes.Add(info);
            }
            var elementClass=kind=="Floor"?typeof(Floor):kind=="Ceiling"?typeof(Ceiling):typeof(Wall);
            foreach(var element in new FilteredElementCollector(doc).OfClass(elementClass))ReadParameters(element,wp,null,true);
            var iterator=doc.ParameterBindings.ForwardIterator();iterator.Reset();var category=doc.Settings.Categories.get_Item(kind=="Floor"?BuiltInCategory.OST_Floors:kind=="Ceiling"?BuiltInCategory.OST_Ceilings:BuiltInCategory.OST_Walls);
            while(iterator.MoveNext())
            {
                var binding=iterator.Current as InstanceBinding;var definition=iterator.Key as InternalDefinition;if(binding==null||definition==null||!binding.Categories.Contains(category))continue;
                var shared=doc.GetElement(definition.Id) as SharedParameterElement;string key=shared!=null?"g:"+shared.GuidValue.ToString("D"):"i:"+definition.Id.GetIdValue();
                wp[key]=new WFParameter{Key=key,Name=definition.Name};
            }
            result.BaseNames["*"]="Помещения";
            result.RoomParameters=rp.Values.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList();result.TypeParameters=tp.Values.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList();result.WallParameters=wp.Values.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList();return result;
        }
        private static void ReadParameters(Element element,Dictionary<string,WFParameter> choices,Dictionary<string,WFValue> values,bool writable,bool roomInstance=false)
        {
            foreach(Parameter p in element.Parameters)
            {if(p.Definition==null||p.StorageType==StorageType.None||(writable&&p.IsReadOnly))continue;
                if(roomInstance&&!ArchitecturalRoomParameter(p))continue;string key=WallFinishParameters.Key(p);choices[key]=new WFParameter{Key=key,Name=p.Definition.Name};if(values!=null)values[key]=WallFinishParameters.Read(p);}
        }
        private static bool ArchitecturalRoomParameter(Parameter parameter)
        {
            if(!(parameter.Element is Room))return false;
            // Revit 2022 GetGroupTypeId converts the legacy enum and throws for some service groups.
            // Read the raw group instead; never pass an unknown value to ParameterUtils.
#if REVIT2024
            return RoomParameterPolicy.IsArchitectural(parameter.Definition.GetGroupTypeId().TypeId,parameter.Definition.GetDataType().TypeId,parameter.Definition.Name);
#else
            var group=parameter.Definition.ParameterGroup;
            if(!Enum.IsDefined(typeof(BuiltInParameterGroup),group))return false;
            return RoomParameterPolicy.IsArchitectural(group.ToString(),parameter.Definition.GetDataType().TypeId,parameter.Definition.Name);
#endif
        }
        internal static void ResolveBoundary(Document doc,BoundarySegment segment,out Element basis,out string key,out string name)
        {
            basis=doc.GetElement(segment.ElementId);string prefix="",label="";var link=basis as RevitLinkInstance;
            if(link!=null){var source=link.GetLinkDocument();basis=source?.GetElement(segment.LinkElementId);prefix="link:"+link.UniqueId+"|";label=link.Name+" / ";}
            var type=basis==null?null:basis.Document.GetElement(basis.GetTypeId());
            if(type!=null){key=prefix+type.UniqueId;name=label+type.Name;}else{key=prefix+"other:"+(basis?.Category?.Id.GetIdValue().ToString()??"none");name=label+(basis?.Category?.Name??"Линии разделения / иная граница");}
        }
    }
}
