using System;
using FinishingSchedulePlugin;
internal static class SkirtingSummaryTests
{
    static int checks;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
    static void Bad(Action action,string name){try{action();}catch(ArgumentException){checks++;return;}throw new Exception(name);}
    public static void Main()
    {
        var a=new[]{new SkirtingItem{Description="Плинтус Б",Length=4},new SkirtingItem{Description="Плинтус А",Length=2},new SkirtingItem{Description="Плинтус А",Length=3}};
        var first=SkirtingSummary.Calculate(a,10);Check(Math.Abs(first.Length-9.9)<1e-10,"sum lengths with reserve once");Check(first.Description=="Плинтус А; Плинтус Б","unique sorted descriptions");
        var second=SkirtingSummary.Calculate(a,10);Check(second.Length==first.Length,"repeat is idempotent, previous result not used");
        var other=SkirtingSummary.Calculate(new[]{new SkirtingItem{Description="Плинтус А",Length=1}},10);Check(Math.Abs(other.Length-1.1)<1e-10,"other room length remains independent");
        var empty=SkirtingSummary.Calculate(new SkirtingItem[0],10);Check(empty.Length==0&&empty.Description=="","no matches clears length and type");
        Check(SkirtingSummary.Calculate(a,0).Length==9,"zero reserve");
        Bad(()=>SkirtingSummary.Calculate(a,-1),"negative reserve");Bad(()=>SkirtingSummary.Calculate(a,double.NaN),"non finite reserve");
        Bad(()=>SkirtingSummary.Calculate(new[]{new SkirtingItem{Description="",Length=1}},0),"missing description");Bad(()=>SkirtingSummary.Calculate(new[]{new SkirtingItem{Description="А",Length=-1}},0),"negative length");
        Console.WriteLine("PASS: "+checks+" per-room plinth quantity checks; no Revit execution.");
    }
}