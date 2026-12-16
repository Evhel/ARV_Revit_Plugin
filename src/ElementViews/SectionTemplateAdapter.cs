#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using ARV.Common;
namespace ARV.ElementViews
{
    internal static class SectionTemplateAdapter
    {
        private static readonly Guid SchemaId=new Guid("ea801cb7-9067-462d-a089-c9d81c913d30");
        internal static View Resolve(Document doc,ViewSection section,View source,HashSet<string> names)
        {
            if(source==null||!source.IsTemplate)throw new InvalidOperationException("Выбранный шаблон больше не существует.");
            if(section.IsValidViewTemplate(source.Id))return source;
            if(source.ViewType!=ViewType.FloorPlan&&source.ViewType!=ViewType.CeilingPlan&&source.ViewType!=ViewType.EngineeringPlan)
                throw new InvalidOperationException("Шаблон несовместим с разрезом: "+source.Name);
            // Keep a versioned snapshot: changing the original plan template must not rewrite older sheets.
            string key=source.UniqueId+"/"+source.VersionGuid+"/"+section.GetTypeId().GetIdValue();
            var schema=Schema.Lookup(SchemaId);
            if(schema!=null)
                foreach(var existing in new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v=>v.IsTemplate&&v.ViewType==ViewType.Section))
                {
                    var entity=existing.GetEntity(schema);
                    if(entity.IsValid()&&entity.Get<string>(schema.GetField("SourceKey"))==key&&section.IsValidViewTemplate(existing.Id))return existing;
                }
            // Revit allows one-time parameter application from a different view type.
            // Only the resulting compatible section template becomes the controlling template.
            section.ViewTemplateId=ElementId.InvalidElementId;
            section.ApplyViewTemplateParameters(source);
            section.Scale=source.Scale;
            section.CropBoxActive=true;section.CropBoxVisible=false;
            doc.Regenerate();
            var adapted=section.CreateViewTemplate();
            adapted.Name=Algorithms.UniqueName(ElementViewMath.Name(source.Name,"_ARV_Разрез",""),names);
            var controlled=new HashSet<ArvId>(source.GetTemplateParameterIds().Select(id=>id.GetIdValue()));
            controlled.ExceptWith(source.GetNonControlledTemplateParameterIds().Select(id=>id.GetIdValue()));
            controlled.Add((int)BuiltInParameter.VIEW_SCALE);
            adapted.SetNonControlledTemplateParameterIds(adapted.GetTemplateParameterIds().Where(id=>!controlled.Contains(id.GetIdValue())).ToList());
            if(schema==null)
            {
                var builder=new SchemaBuilder(SchemaId);builder.SetSchemaName("ARV_SectionTemplateSnapshot_v1");
                builder.SetReadAccessLevel(AccessLevel.Public);builder.SetWriteAccessLevel(AccessLevel.Public);
                builder.AddSimpleField("SourceKey",typeof(string));schema=builder.Finish();
            }
            var marker=new Entity(schema);marker.Set(schema.GetField("SourceKey"),key);adapted.SetEntity(marker);
            if(!section.IsValidViewTemplate(adapted.Id))throw new InvalidOperationException("Не удалось подготовить шаблон разреза из «"+source.Name+"».");
            return adapted;
        }
    }
}
