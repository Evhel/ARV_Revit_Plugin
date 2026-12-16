using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using ARV.LayerFlag;
internal static class LayerFlagRowLayoutTests
{
    private static bool Rejects(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
    public static void Run(Action<bool,string> check)
    {
        check(new FlagSettings().WrapText && new FlagSettings().MaxRowWidthMm==80,"new flags default to family text wrapping with requested 80 mm cap");
        check(RowLayout.Width(12,80)<RowLayout.Width(38,80) && RowLayout.Width(200,80)==80,"measured text widths stay compact and obey the 80 mm cap");
        check(RowLayout.Width(0,80)==15,"short or missing names retain compact minimum underline width");
        foreach(double invalid in new[]{0.0,19,301,double.NaN,double.PositiveInfinity})check(Rejects(()=>RowLayout.Width(10,invalid)),"invalid row width rejected: "+invalid);
        var metrics=new[]{new RowMetrics{WidthMm=32,TextHeightMm=2.5},new RowMetrics{WidthMm=80,TextHeightMm=6},new RowMetrics{WidthMm=49,TextHeightMm=2.5}};
        var normal=RowLayout.Arrange(metrics,false,false);
        check(normal.All(row=>row.WidthMm==80) && normal[1].HeightMm>normal[0].HeightMm,"all underlines match longest row while wrapped text retains its own height");
        check(Math.Abs(normal.Last().UnderlineMm)<1e-9 && normal[0].UnderlineMm==normal[1].TopMm && normal[1].UnderlineMm==normal[2].TopMm,"above placement stacks without overlap and ends at insertion base");
        var compact=RowLayout.Arrange(new[]{new RowMetrics{WidthMm=21,TextHeightMm=2.5},new RowMetrics{WidthMm=43,TextHeightMm=2.5}},false,false);
        check(compact.All(row=>row.WidthMm==43),"short labels use actual longest underline rather than fixed 80 mm");
        var left=RowLayout.Arrange(metrics,true,false);var below=RowLayout.Arrange(metrics,false,true);
        check(left.All(row=>row.LeftMm==-row.WidthMm) && below[0].TopMm==0 && below.Last().UnderlineMm<0,"wall-left and below-floor layouts extend away from the arrow");
        check(RowLayout.Text(new LayerRow{Name="Материал",ThicknessMm=0})=="Материал" && RowLayout.Text(new LayerRow{Name="Материал",ThicknessMm=10}).EndsWith("10 мм"),"row text preserves hidden zero thickness and mm suffix");
        check(RowLayout.Text(new LayerRow{Name="-",ThicknessMm=10,NominalVariableThickness=true}).Contains("от 10 мм (перем.)"),"missing selected material name does not lose variable thickness indication");
        var doc=new Document();var source=new Floor{Id=new ElementId(1),StableUid="source"};doc.Elements[1]=source;
        var spine=new CurveElement{Id=new ElementId(10),GeometryCurve=Line.CreateBound(new XYZ(4,5,6),new XYZ(4,5,8))};doc.Elements[10]=spine;
        var group=new Group{Id=new ElementId(20),Document=doc};group.Members.Add(spine.Id);doc.Elements[20]=group;
        FlagBindings.MarkAnchor(spine);FlagBindings.Write(group,new Element[]{source},new XYZ(4,5,6));
        check(FlagBindings.Has(group) && FlagBindings.Sources(doc,FlagBindings.Read(group)).Single().Element==source,"group binding preserves exact source UID with new metadata");
        check(FlagBindings.Anchor(group,FlagBindings.Read(group)).DistanceTo(new XYZ(4,5,6))<1e-9,"group insertion anchor comes from its own marked member");
        spine.GeometryCurve=Line.CreateBound(new XYZ(7,9,6),new XYZ(7,9,8));
        check(FlagBindings.Anchor(group,FlagBindings.Read(group)).DistanceTo(new XYZ(7,9,6))<1e-9,"manual group movement follows member anchor rather than cached world coordinate");
        var gs=Schema.Lookup(new Guid("a15c7bd0-5f69-4774-a5a9-bf060a05e637"));
        var copiedSpine=new CurveElement{Id=new ElementId(11),GeometryCurve=Line.CreateBound(new XYZ(14,5,6),new XYZ(14,5,8))};copiedSpine.SetEntity(spine.GetEntity(gs));doc.Elements[11]=copiedSpine;
        var copy=new Group{Id=new ElementId(21),Document=doc};copy.Members.Add(copiedSpine.Id);copy.SetEntity(group.GetEntity(gs));
        check(FlagBindings.Anchor(copy,FlagBindings.Read(copy)).DistanceTo(new XYZ(14,5,6))<1e-9,"copied group resolves its own marked member instead of original member UID");
        group.Members.Clear();check(Rejects(()=>FlagBindings.Anchor(group,FlagBindings.Read(group))),"missing group anchor rejects refresh without guessing");
        group.Members.Add(spine.Id);group.Members.Add(copiedSpine.Id);check(Rejects(()=>FlagBindings.Anchor(group,FlagBindings.Read(group))),"multiple group anchors reject ambiguous refresh");
        var legacySchema=new SchemaBuilder(new Guid("CB46C9F5-CCDD-434F-B483-C2A477B661D2"));legacySchema.AddSimpleField("ParameterKey",typeof(string));legacySchema.AddArrayField("ExcludedMaterials",typeof(string));var old=legacySchema.Finish();
        var store=DataStorage.Create(doc);var entity=new Entity(old);entity.Set(old.GetField("ParameterKey"),"name");entity.Set<IList<string>>(old.GetField("ExcludedMaterials"),new List<string>{"material"});store.SetEntity(entity);
        var settings=SettingsStore.Read(doc);
        check(settings.ParameterKey=="name" && settings.Excluded.Contains("material") && settings.MaxRowWidthMm==80,"v2 settings retain explicit parameter/exclusions and initialize width to 80");
        settings.MaxRowWidthMm=91.5;settings.TextTypeUniqueId="text-type-uid";settings.WrapText=false;SettingsStore.Write(doc,settings);var restored=SettingsStore.Read(doc);
        check(!restored.WrapText && restored.MaxRowWidthMm==91.5 && restored.TextTypeUniqueId=="text-type-uid" && restored.ParameterKey=="name" && restored.Excluded.Contains("material"),"v3 settings round trip layout, fractional width, text type and original settings");
        check(!store.GetEntity(old).IsValid(),"settings migration removes obsolete entity from the same storage");
        var currentSchema=Schema.Lookup(new Guid("975c6e43-781a-42cf-a4dc-56d00ad90fe9"));
        var previous=store.GetEntity(currentSchema);previous.Set(currentSchema.GetField("Layout"),"rows;80;text-type-uid");store.SetEntity(previous);
        check(SettingsStore.Read(doc).WrapText && SettingsStore.Read(doc).MaxRowWidthMm==80,"v1.13 group format migrates to family wrapping with the same width");
        previous.Set(currentSchema.GetField("Layout"),"family;91.5;text-type-uid");store.SetEntity(previous);
        check(SettingsStore.Read(doc).WrapText && SettingsStore.Read(doc).MaxRowWidthMm==91.5,"old classic format also enables the requested new family wrapping while retaining its limit");

    }
}
