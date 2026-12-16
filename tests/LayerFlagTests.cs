using System;
using System.Collections.Generic;
using System.Linq;
using ARV.LayerFlag;
internal static class LayerFlagTests
{
    private static HostSlice Slice(int id, double start, double end, bool reverse, params string[] names)
    {
        var slice = new HostSlice { ElementId=id, Start=start, End=end, Reverse=reverse };
        slice.Layers.AddRange(names.Select((n,i) => new LayerRow { MaterialKey=n, Name=n, ThicknessMm=i+1, Source=id.ToString() }));
        return slice;
    }
    public static void Run(Action<bool,string> check)
    {
        var empty = new HashSet<string>();
        var inner = Slice(10,2,3,false,"concrete","plaster");
        var outer = Slice(20,0,2,true,"brick","insulation");
        var rows = LayerOrder.Build(new[]{inner,outer},empty,0.001);
        check(rows.Select(r=>r.Name).SequenceEqual(new[]{"insulation","brick","concrete","plaster"}),"flag spatial order, opposite wall orientation, collector order ignored");
        check(rows[0].ThicknessMm==2 && rows[1].ThicknessMm==1,"flag thickness stays with material after reversal");
        var repeat = LayerOrder.Build(new[]{Slice(1,0,1,false,"paint","brick","paint"),Slice(2,1,2,false,"paint")},empty,0.001);
        check(repeat.Count(r=>r.Name=="paint")==3,"flag repeated materials preserved across hosts and layers");
        var excluded=LayerOrder.Build(new[]{inner,outer},new HashSet<string>{"brick","plaster"},0.001);
        check(excluded.Select(r=>r.Name).SequenceEqual(new[]{"insulation","concrete"}),"flag exclusions preserve order and matching thickness");
        check(LayerOrder.Build(new[]{Slice(1,0,1,false,"a")},new HashSet<string>{"a"},0.001).Count==0,"flag all exclusions produce no rows");
        var zero=Slice(1,0,1,false,"membrane");zero.Layers[0].ThicknessMm=0;
        check(LayerOrder.Build(new[]{zero},empty,0.001).Count==1,"flag zero thickness membrane preserved");
        check(zero.Layers[0].ThicknessText=="" && zero.Layers[0].ThicknessCellText=="\u200B","flag membrane thickness label");
        check(new LayerRow{ThicknessMm=12.3456}.ThicknessText=="12,346 мм","flag millimeter precision and Russian formatting");
        check(new LayerRow{ThicknessMm=20,MaximumThicknessMm=80}.ThicknessText=="20–80 мм","variable thickness renders minimum to maximum");
        check(new LayerRow{ThicknessMm=0,MaximumThicknessMm=50}.ThicknessCellText=="0–50 мм","zero minimum does not suppress a nonzero variable range");
        check(new LayerRow{ThicknessMm=20,MaximumThicknessMm=20}.ThicknessText=="20 мм","unchanged variable layer renders a single thickness");
        check(new LayerRow{ThicknessMm=0,MaximumThicknessMm=0}.ThicknessCellText=="\u200B","all-zero range remains visually blank");
        check(LayerOrder.SingleLine(" A\r\n B\tC  ")=="A B C","flag material value newlines cannot break row alignment");
        bool overlap=false;
        try{LayerOrder.Build(new[]{Slice(1,0,2,false,"a"),Slice(2,1,3,false,"b")},empty,0.001);}catch(InvalidOperationException){overlap=true;}
        check(overlap,"flag overlap ambiguity rejected");
        bool invalid=false;
        try{LayerOrder.Build(new[]{Slice(1,1,1,false,"a")},empty,0.001);}catch(InvalidOperationException){invalid=true;}
        check(invalid,"flag empty spatial interval rejected");
        check(LayerOrder.Build(new[]{Slice(1,0,1,false,"a"),Slice(2,1.01,2,false,"b")},empty,0.001).Count==2,"flag physical gaps do not invent material layers");
        var merged=LayerOrder.Merge(new[]{new SliceInterval(2,1),new SliceInterval(0,1),new SliceInterval(4,5)},0.001);
        check(merged.Count==2 && merged[0].Start==0 && merged[0].End==2,"flag adjoining geometry solids merged independently of input order");
        check(LayerOrder.Merge(new[]{new SliceInterval(0,3),new SliceInterval(1,2)},0.001).Single().End==3,"flag duplicate/nested geometry intervals not counted twice");
        check(LayerOrder.Merge(new[]{new SliceInterval(0,0.0001)},0.001).Count==0,"flag tangent fragments ignored");
        check(LayerOrder.Build(new[]{Slice(1,0,1,false,"a"),Slice(2,0.9995,2,false,"b")},empty,0.001).Count==2,"flag seam numerical tolerance");
        check(rows.AsEnumerable().Reverse().Select(r=>r.Name).SequenceEqual(new[]{"plaster","concrete","brick","insulation"}),"flag global reverse differs from reversing host order alone");
    }
}
