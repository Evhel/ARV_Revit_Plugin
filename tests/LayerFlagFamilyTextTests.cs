using System;
using System.Globalization;
using System.Linq;
using ARV.LayerFlag;
internal static class LayerFlagFamilyTextTests
{
    private static bool Rejects(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
    public static void Run(Action<bool,string> check)
    {
        Func<string,double> measure=text=>StringInfo.ParseCombiningCharacters(text).Length;
        var rows=new[]{new LayerRow{Name="Длинное название материала",ThicknessMm=150},new LayerRow{Name="Бетон",ThicknessMm=200}};
        var block=FamilyTextLayout.Build(rows,20,true,measure);
        check(block.WidthMm==20 && block.Names.SequenceEqual(new[]{"Длинное","название","материала","Бетон"}),"family wraps full material names without losing words at the common width");
        check(block.Lines.SequenceEqual(new[]{false,false,true,true}),"only last text line of each layer receives an underline");
        check(block.Thicknesses.SequenceEqual(new[]{"\u00a0","\u00a0","150 мм","200 мм"}),"thickness aligns with the final name line while placeholders preserve preceding lines");
        check(block.Names.Zip(block.Thicknesses,(name,thickness)=>measure(name)+(string.IsNullOrWhiteSpace(thickness)?0:measure(thickness))+3).All(width=>width<=20),"wrapped rows fit name and thickness within the common sheet width");
        var shortBlock=FamilyTextLayout.Build(new[]{new LayerRow{Name="Бетон",ThicknessMm=200}},80,true,measure);
        check(shortBlock.WidthMm==15 && shortBlock.Names.Count==1 && shortBlock.Lines.Single(),"short family labels keep compact common width rather than stretching to 80 mm");
        var plain=FamilyTextLayout.Build(rows,20,false,measure);
        check(plain.Names.Count==2 && plain.WidthMm>20 && plain.Lines.All(value=>value),"disabled wrapping preserves one family row and underline per layer");
        var zero=FamilyTextLayout.Build(new[]{new LayerRow{Name="-",ThicknessMm=0}},80,true,measure);
        check(zero.Thicknesses.Single()=="\u200b" && !zero.Thicknesses.Single().Contains("0"),"known zero thickness stays blank in the family label without a question mark");
        var variable=FamilyTextLayout.Build(new[]{new LayerRow{Name="Утеплитель",ThicknessMm=10,NominalVariableThickness=true}},80,true,measure);
        check(variable.Thicknesses.Last()=="от 10 мм (перем.)","variable thickness wording survives family wrapping");
        string unicode=string.Concat(Enumerable.Repeat("а\u0301😀",12));
        var split=FamilyTextLayout.Build(new[]{new LayerRow{Name=unicode}},20,true,measure);
        check(string.Concat(split.Names)==unicode && split.Names.All(name=>!char.IsHighSurrogate(name.Last()) && name.First()!='\u0301'),"long uninterrupted names split at Unicode text elements without broken pairs or accents");
        var limit=Enumerable.Range(0,64).Select(i=>new LayerRow{Name="-"}).ToArray();
        check(FamilyTextLayout.Build(limit,80,true,measure).Names.Count==64,"all 64 supported family text lines remain available");
        check(Rejects(()=>FamilyTextLayout.Build(limit.Concat(new[]{new LayerRow{Name="-"}}).ToArray(),80,true,measure)),"overflow rejects without truncating materials");
        check(Rejects(()=>FamilyTextLayout.Build(rows,20,true,text=>double.NaN)),"invalid text measurement rejects rather than building incomplete family output");
        check(Rejects(()=>FamilyTextLayout.Build(rows,19,true,measure)),"family wrapping validates sheet width limits");
        check(Rejects(()=>FamilyTextLayout.Build(rows,20,true,text=>text.EndsWith("мм")?25:text.Length)),"thickness wider than the cap reports a useful error");
        check(FamilyTextLayout.LineParameter(1)=="Показать линию 01" && FamilyTextLayout.LineParameter(64)=="Показать линию 64","line visibility controls have stable Russian instance names");
    }
}
