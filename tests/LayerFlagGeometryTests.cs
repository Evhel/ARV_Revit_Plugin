using System;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.LayerFlag;
internal static class LayerFlagGeometryTests
{
    private static int checks;
    private static void Check(bool ok,string name) { if(!ok)throw new Exception(name);checks++; }
    private static void Reject(Action action,string name)
    { bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Check(rejected,name); }
    private static CompoundStructure Structure(params double[] widths)
    {
        var cs=new CompoundStructure{Width=widths.Sum()};
        cs.Layers.AddRange(widths.Select((width,index)=>new CompoundStructureLayer{Width=width,Material=index+1}));return cs;
    }
    public static int Main()
    {
        var doc=new Document();var type=new HostObjAttributes{Structure=Structure(70/304.8)};doc.Elements[10]=type;
        var floor=new Floor{FailGeometry=true};
        var rows=LayerGeometry.Composition(doc,floor,new FlagSettings(),0);
        Check(rows.Count==1 && Math.Abs(rows[0].ThicknessMm-70)<1e-8 && floor.GeometryReads==0,"composition reads nominal 70 mm without geometry, normal or user line");
        doc.Elements[11]=new Level{ProjectElevation=20};
        var wall=new Wall();wall.Parameters[BuiltInParameter.WALL_BASE_OFFSET]=new Parameter{Number=0.25};wall.Parameters[BuiltInParameter.WALL_USER_HEIGHT_PARAM]=new Parameter{Number=10};
        var source=Structure(1,1);source.IsVerticallyCompound=true;source.AtHeight=(height,offset)=>offset<5 ? Structure(1) : Structure(0.25,0.75);type.Structure=source;
        var low=LayerGeometry.Composition(doc,wall,new FlagSettings(),22.75);var high=LayerGeometry.Composition(doc,wall,new FlagSettings(),28);
        Check(low.Count==1 && high.Count==2,"vertically compound wall reads the actual local type composition when available");
        Check(Math.Abs(source.SampledHeight-10)<1e-8 && Math.Abs(source.SampledOffset-7.75)<1e-8,"local wall composition uses project levels, offsets and selected elevation");
        Check(Math.Abs(high[0].ThicknessMm-76.2)<1e-8 && Math.Abs(high[1].ThicknessMm-228.6)<1e-8,"local wall widths come directly from compound-structure layers");
        doc.Elements[12]=new Level{ProjectElevation=32};wall.Parameters[BuiltInParameter.WALL_HEIGHT_TYPE]=new Parameter{Id=new ElementId(12)};wall.Parameters[BuiltInParameter.WALL_TOP_OFFSET]=new Parameter{Number=-0.75};
        LayerGeometry.Composition(doc,wall,new FlagSettings(),23);
        Check(Math.Abs(source.SampledHeight-11)<1e-8,"wall top constraint and offset determine local sample height");
        source.AtHeight=(height,offset)=>null;
        Check(LayerGeometry.Composition(doc,wall,new FlagSettings(),23).Count==2,"unavailable local wall section falls back to full type composition without refusing placement");
        type.Structure=null;Reject(()=>LayerGeometry.Composition(doc,wall,new FlagSettings(),23),"missing type composition is still reported instead of fabricated");
        LayerFlagBehaviorTests.Run(Check);
        LayerFlagVariableTests.Run(Check);
        LayerFlagGraphicsTests.Run(Check);
        LayerFlagPlacementReportsTests.Run(Check);
        LayerFlagBindingTests.Run(Check);
        LayerFlagLinkTests.Run(Check);
        LayerFlagFormulaTests.Run(Check);
        LayerFlagMixedSelectionTests.Run(Check);
        LayerFlagRollbackSettingsTests.Run(Check);
        LayerFlagTextFormatTests.Run(Check);
        Console.WriteLine("PASS: "+checks+" layer-flag geometry regressions against actual LayerGeometry.cs with limited API doubles; Revit not launched.");
        return 0;
    }
}
