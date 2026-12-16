using ARV.Common;
#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
namespace ARV.Productivity
{
    [DataContract]
    internal sealed class WallGraphicsSnapshot
    {
        [DataMember] public string ElementUid;
        [DataMember] public int Projection,Cut,SurfaceColor,CutColor; [DataMember] public ArvId SurfacePattern,CutPattern,AppliedPattern;
        [DataMember] public bool SurfaceVisible,CutVisible;
    }
    internal static class FinishWallGraphics
    {
        private static readonly Guid Id=new Guid("c170f986-5f7a-4017-9c8b-9c9728be9a26");
        private const int Red=0xDC1E46;
        private static int Encode(Color color)=>color!=null&&color.IsValid?(color.Red<<16)|(color.Green<<8)|color.Blue:-1;
        private static Color Decode(int color)=>color<0?Color.InvalidColorValue:new Color((byte)(color>>16),(byte)(color>>8),(byte)color);
        private static ElementId Pattern(Document doc,ArvId id)=>id>=0&&doc.GetElement(ARV.Common.ElementIds.Create(id)) is FillPatternElement?ARV.Common.ElementIds.Create(id):ElementId.InvalidElementId;
        private static List<WallGraphicsSnapshot> Read(View view)
        {
            var schema=Schema.Lookup(Id);if(schema==null)return new List<WallGraphicsSnapshot>();var entity=view.GetEntity(schema);if(!entity.IsValid())return new List<WallGraphicsSnapshot>();
            using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(entity.Get<string>(schema.GetField("Json")))))return (List<WallGraphicsSnapshot>)new DataContractJsonSerializer(typeof(List<WallGraphicsSnapshot>)).ReadObject(stream);
        }
        private static void Write(View view,List<WallGraphicsSnapshot> values)
        {
            var schema=Schema.Lookup(Id);
            if(schema==null){var builder=new SchemaBuilder(Id);builder.SetSchemaName("ARV_WallCheckGraphics_v1");builder.SetReadAccessLevel(AccessLevel.Public);builder.SetWriteAccessLevel(AccessLevel.Public);builder.AddSimpleField("Json",typeof(string));schema=builder.Finish();}
            using(var stream=new MemoryStream())
            {new DataContractJsonSerializer(typeof(List<WallGraphicsSnapshot>)).WriteObject(stream,values);var entity=new Entity(schema);entity.Set(schema.GetField("Json"),Encoding.UTF8.GetString(stream.ToArray()));view.SetEntity(entity);}
        }
        internal static void Apply(View view,ICollection<ElementId> bad)
        {
            var doc=view.Document;var previous=Read(view);
            foreach(var old in previous)
            {
                var element=doc.GetElement(old.ElementUid);if(element==null)continue;
                var current=view.GetElementOverrides(element.Id);
                // Restore only fields still carrying our red; retain later manual edits and all unrelated settings.
                if(Encode(current.ProjectionLineColor)==Red)current.SetProjectionLineColor(Decode(old.Projection));
                if(Encode(current.CutLineColor)==Red)current.SetCutLineColor(Decode(old.Cut));
                if(old.AppliedPattern>=0&&Encode(current.SurfaceForegroundPatternColor)==Red&&current.SurfaceForegroundPatternId.GetIdValue()==old.AppliedPattern&&current.IsSurfaceForegroundPatternVisible)
                {current.SetSurfaceForegroundPatternColor(Decode(old.SurfaceColor));current.SetSurfaceForegroundPatternId(Pattern(doc,old.SurfacePattern));current.SetSurfaceForegroundPatternVisible(old.SurfaceVisible);}
                if(old.AppliedPattern>=0&&Encode(current.CutForegroundPatternColor)==Red&&current.CutForegroundPatternId.GetIdValue()==old.AppliedPattern&&current.IsCutForegroundPatternVisible)
                {current.SetCutForegroundPatternColor(Decode(old.CutColor));current.SetCutForegroundPatternId(Pattern(doc,old.CutPattern));current.SetCutForegroundPatternVisible(old.CutVisible);}
                view.SetElementOverrides(element.Id,current);
            }
            var solid=new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>().FirstOrDefault(p=>p.GetFillPattern().IsSolidFill);
            var next=new List<WallGraphicsSnapshot>();
            foreach(var id in bad)
            {
                var element=doc.GetElement(id);var current=view.GetElementOverrides(id);
                next.Add(new WallGraphicsSnapshot{AppliedPattern=solid?.Id.GetIdValue()??-1,ElementUid=element.UniqueId,Projection=Encode(current.ProjectionLineColor),Cut=Encode(current.CutLineColor),SurfaceColor=Encode(current.SurfaceForegroundPatternColor),CutColor=Encode(current.CutForegroundPatternColor),SurfacePattern=current.SurfaceForegroundPatternId.GetIdValue(),CutPattern=current.CutForegroundPatternId.GetIdValue(),SurfaceVisible=current.IsSurfaceForegroundPatternVisible,CutVisible=current.IsCutForegroundPatternVisible});
                current.SetProjectionLineColor(Decode(Red));current.SetCutLineColor(Decode(Red));
                if(solid!=null){current.SetSurfaceForegroundPatternId(solid.Id);current.SetSurfaceForegroundPatternColor(Decode(Red));current.SetSurfaceForegroundPatternVisible(true);current.SetCutForegroundPatternId(solid.Id);current.SetCutForegroundPatternColor(Decode(Red));current.SetCutForegroundPatternVisible(true);}
                view.SetElementOverrides(id,current);
            }
            Write(view,next);
        }
    }
}
