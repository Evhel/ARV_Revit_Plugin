using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using ARV.LayerFlag;
internal static class LayerFlagMixedSelectionTests
{
    private static bool Rejects(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
    public static void Run(Action<bool,string> check)
    {
        var host=new Document();var linked=new Document();
        var floor=new Floor{Id=new ElementId(1),Category=new Category{Id=new ElementId(200)}};host.Elements[1]=floor;
        var roof=new RoofBase{Id=new ElementId(2),Category=new Category{Id=new ElementId(400)}};host.Elements[2]=roof;
        var wall=new Wall{Id=new ElementId(3),Category=new Category{Id=new ElementId(300)}};host.Elements[3]=wall;
        var link=new RevitLinkInstance{Id=new ElementId(100),LinkedDocument=linked};host.Elements[100]=link;
        var a=new Reference{ElementId=floor.Id};var b=new Reference{ElementId=roof.Id};var c=new Reference{ElementId=link.Id};
        var ui=new UIDocument{Document=host};ui.Selection.SetPicks(a);ui.Selection.SetBatches(new[]{a,b,a});
        var picked=FlagSelection.Pick(ui);
        check(picked.Count==2 && picked.All(source=>source.Document==host && source.Link==null),"whole-element selection returns unique sources from current model only");
        check(ui.Selection.PickTypes.All(type=>type==ObjectType.Element),"selection never uses face or linked-element modes");
        check(ui.Selection.FirstPicks==1 && ui.Selection.MultiPicks==1 && ui.Selection.Initial.Single()==a,"first whole element is highlighted and preselected without another click");
        check(!new HostFilter().AllowElement(link) && !new HostFilter(floor).AllowElement(link),"loaded RVT links are rejected before and after first selection");
        check(!new HostFilter(floor).AllowReference(c,new XYZ(0,0,0)),"face and linked references are rejected");
        check(new HostFilter(floor).AllowElement(roof) && !new HostFilter(floor).AllowElement(wall),"roofs and floors remain one group while walls cannot be mixed");
        var active=new View();FlagCutVisibility.Test=(e,v)=>e.Id.IntegerValue==roof.Id.IntegerValue;
        check(!new HostFilter(active).AllowElement(floor)&&new HostFilter(active).AllowElement(roof),"active-view selection rejects elements that are not cut");
        FlagCutVisibility.Test=(e,v)=>true;
        ui.Selection.SetPicks(a);ui.Selection.SetBatches(new Reference[0]);
        check(FlagSelection.Pick(ui).Count==0,"removing every element leaves no stale first source");
        ui.Selection.SetPicks(a);ui.Selection.SetBatches((System.Collections.Generic.IList<Reference>)null);
        check(FlagSelection.Pick(ui).Count==0,"Esc during native multiple selection cancels the entire unconfirmed set");
        ui.Selection.SetPicks();ui.Selection.SetBatches();
        check(FlagSelection.Pick(ui).Count==0,"Esc before the first element cancels normally");
        ui.Selection.SetPicks(a);ui.Selection.SetBatches(new[]{a,c});
        check(Rejects(()=>FlagSelection.Pick(ui)),"unexpected linked reference cannot bypass the final source validation");
    }
}
