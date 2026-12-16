using System;
using ARV.LayerFlag;
internal static class LayerFlagTextFormatTests
{
    private static bool Rejects(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
    public static void Run(Action<bool,string> check)
    {
        check(FlagTextFormat.FamilyName(false)=="ARV_Флажок" && FlagTextFormat.FamilyName(true)=="ARV_Флажок_0.85","creation selects the exact user-supplied family names");
        bool compact;
        check(FlagTextFormat.TryGetCompact("ARV_Флажок_0.85",out compact) && compact,"existing compact family keeps its own format independently of new-placement settings");
        check(FlagTextFormat.TryGetCompact("ARV_Флажок",out compact) && !compact && FlagTextFormat.TryGetCompact("ARV_Флажок_2",out compact) && !compact,"normal and legacy flags remain normal when the creation setting changes");
        check(!FlagTextFormat.TryGetCompact("ARV_Флажок_3",out compact),"unrelated family cannot silently become a compact or normal flag");
        foreach(double width in new[]{0.0,8.0,12.0,40.0,100.0,250.0})
            check(Math.Abs(FlagTextFormat.Width(width,true)/FlagTextFormat.Width(width,false)-0.85)<1e-10,"complete line width, minimum and padding scale to 0.85: "+width);
        check(Math.Abs(FlagTextFormat.Width(97,true)-85)<1e-10,"100 mm normal underline becomes 85 mm, without double compression");
        check(FlagTextFormat.NormalWidthScale(0.85,true)==1 && FlagTextFormat.NormalWidthScale(1,false)==1,"compressed family metrics normalize before applying the single final 0.85 factor");
        check(Rejects(()=>FlagTextFormat.NormalWidthScale(1,true)),"renaming an uncompressed family cannot pass the compact font check");
        check(Rejects(()=>FlagTextFormat.NormalWidthScale(0.7,true)),"wrong compact font factor is reported rather than shrinking lines around mismatched text");
        foreach(double value in new[]{double.NaN,double.PositiveInfinity,-1.0})check(Rejects(()=>FlagTextFormat.Width(value,true)),"invalid width is rejected: "+value);
    }
}
