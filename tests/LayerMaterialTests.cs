using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.Revit.DB;
using ARV.RoofLayerHost;
using ARV.Productivity;

// Deliberately small API doubles: these checks exercise selection and names,
// not Revit painting, parameter association or material takeoff.
namespace Autodesk.Revit.DB
{
    public class XYZ
    {
        public double X, Y, Z;
        public XYZ(double x, double y, double z) { X=x; Y=y; Z=z; }
        public static XYZ operator -(XYZ a, XYZ b) => new XYZ(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public double DotProduct(XYZ b) => X*b.X+Y*b.Y+Z*b.Z;
    }
    public class PlanarFace
    {
        public XYZ FaceNormal, Origin;
        public PlanarFace(XYZ n, XYZ p) { FaceNormal=n; Origin=p; }
    }
}
class LayerMaterialTests
{
    static int checks;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static void Reject(Action action, string message)
    {
        bool rejected=false;
        try { action(); } catch(ArgumentException) { rejected=true; } catch(InvalidOperationException) { rejected=true; }
        Check(rejected,message);
    }
    static PlanarFace Face(double nx,double ny,double nz,double x,double y,double z) =>
        new PlanarFace(new XYZ(nx,ny,nz),new XYZ(x,y,z));
    static void Main()
    {
        double t=100/304.8;
        var bottom=Face(0,0,-1,0,0,-t);
        var top=Face(0,0,1,0,0,0);
        var wall=Face(1,0,0,5,0,0);
        Check(LayerBottomFace.Find(new[]{top,wall,bottom},t)==bottom,"Horizontal bottom");
        double s=Math.Sqrt(0.5);
        var inclinedBottom=Face(s,0,-s,s*t,0,-s*t);
        var inclinedTop=Face(-s,0,s,0,0,0);
        // A mitred wall points down, but is not a bottom cap.
        var mitre=Face(-s,0,-s,10,0,0);
        Check(LayerBottomFace.Find(new[]{mitre,inclinedTop,inclinedBottom},t)==inclinedBottom,"Inclined cap, downward mitre");
        Check(LayerBottomFace.Find(new[]{bottom,wall,top},t)==bottom,"Independent of face order");
        Reject(()=>LayerBottomFace.Find(new[]{top,wall},t),"Missing bottom rejected");
        Reject(()=>LayerBottomFace.Find(new[]{bottom,top},t*2),"Wrong thickness rejected");
        Reject(()=>LayerBottomFace.Find(new[]{bottom,top,Face(0,0,-1,3,0,-t)},t),"Ambiguous caps rejected");
        Reject(()=>LayerBottomFace.Find(new PlanarFace[0],t),"Empty geometry rejected");
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
        Check(FoundationLayerName.Create(" Бетон ",100)=="Подготовка_Слой_Бетон_100","Requested name");
        Check(FoundationLayerName.Create("Гидроизоляция",2.5)=="Подготовка_Слой_Гидроизоляция_2.5","Decimal thickness");
        Reject(()=>FoundationLayerName.Create(" ",100),"Empty name rejected");
        foreach(char c in "\\/:{}[]|;<>?`~*\"")
            Reject(()=>FoundationLayerName.Create("Бетон"+c,100),"Invalid symbol "+c);
        Reject(()=>FoundationLayerName.Create("Бетон\n",100+double.NaN),"NaN rejected");
        Reject(()=>FoundationLayerName.Create("Бетон",double.PositiveInfinity),"Infinity rejected");
        Reject(()=>FoundationLayerName.Create("Бетон",0),"Zero rejected");
        string name=FoundationLayerName.Create("Бетон",100);
        Check(FoundationLayerName.Available(name,new string[0])==name,"Original name available");
        Check(FoundationLayerName.Available(name,new[]{name.ToUpperInvariant(),name+"_2"})==name+"_3","Case insensitive collision");
        Console.WriteLine("PASS: "+checks+" material-face selection and family-name checks (doubles; no native Revit).");
    }
}
