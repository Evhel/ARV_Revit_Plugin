using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
namespace Autodesk.Revit.Exceptions { public class InvalidOperationException:Exception{} public class ArgumentException:Exception{} public class RegenerationFailedException:Exception{} }
namespace Autodesk.Revit.DB
{
    public enum BuiltInCategory { OST_GenericAnnotation=1 }
    public enum ViewDetailLevel { Fine }
    public class Category {public ElementId Id=new ElementId(1);}
    public class ElementId {public int IntegerValue;public ElementId(int value){IntegerValue=value;}}
    public class Element {public GeometryElement Geometry;public bool FailGeometry;public GeometryElement get_Geometry(Options options){if(FailGeometry)throw new Autodesk.Revit.Exceptions.InvalidOperationException();return Geometry;}}
    public class Family:Element {public string Name;public Category FamilyCategory=new Category();}
    public class Document
    {
        public List<Family> Families=new List<Family>();public List<string> Loads=new List<string>();public int Transactions;public string RejectName;
        public bool LoadFamily(string path,out Family family){string name=System.IO.Path.GetFileNameWithoutExtension(path);Loads.Add(path);family=null;if(name==RejectName)return false;family=new Family{Name=name};Families.Add(family);return true;}
    }
    public class FilteredElementCollector:IEnumerable<Family>
    {readonly Document doc;public FilteredElementCollector(Document d){doc=d;}public FilteredElementCollector OfClass(Type type){return this;}public IEnumerator<Family> GetEnumerator(){return doc.Families.GetEnumerator();}IEnumerator IEnumerable.GetEnumerator(){return GetEnumerator();}}
    public class Transaction:IDisposable
    {readonly Document doc;readonly List<Family> before;bool committed;public Transaction(Document doc,string name){this.doc=doc;before=doc.Families.ToList();}public void Start(){doc.Transactions++;}public void Commit(){committed=true;}public void Dispose(){if(!committed)doc.Families=before;}}
    public class XYZ
    {public double X,Y,Z;public XYZ(double x,double y,double z){X=x;Y=y;Z=z;}public double DotProduct(XYZ b){return X*b.X+Y*b.Y+Z*b.Z;}public static XYZ operator -(XYZ a,XYZ b){return new XYZ(a.X-b.X,a.Y-b.Y,a.Z-b.Z);}}
    public class Plane:IDisposable
    {public XYZ Normal,Origin;public static Plane CreateByNormalAndOrigin(XYZ n,XYZ p){return new Plane{Normal=n,Origin=p};}public void Dispose(){}}
    public class View {public XYZ Origin=new XYZ(0,0,0),ViewDirection=new XYZ(0,0,1);}
    public class Options {public ViewDetailLevel DetailLevel;public bool IncludeNonVisibleObjects;}
    public class GeometryElement:List<object>,IDisposable {public void Dispose(){}}
    public class GeometryInstance {public GeometryElement Geometry;public GeometryElement GetInstanceGeometry(){return Geometry;}}
    public class Mesh {public List<XYZ> Vertices;}
    public class Face {public List<XYZ> Points;public Mesh Triangulate(){return new Mesh{Vertices=Points};}}
    public class Solid:IDisposable {public double Volume;public List<Face> Faces;public double HalfFraction;public void Dispose(){}}
    public static class BooleanOperationsUtils {public static Solid CutWithHalfSpace(Solid solid,Plane plane){return new Solid{Volume=solid.Volume*solid.HalfFraction};}}
    public class Room {public Dictionary<string,string> Values=new Dictionary<string,string>();}
    public static class UnitTypeId {public const int SquareMeters=1;}
    public static class UnitUtils {public static double ConvertFromInternalUnits(double area,int unit){return area*.09290304;}}
}
namespace ARV.Common
{
    public static class RevitSupport
    {public static void Commit(Autodesk.Revit.DB.Transaction tx){tx.Commit();}public static void SetText(Autodesk.Revit.DB.Room room,string key,string value){room.Values[key]=value;}}
}
namespace ARV.LayerFlag
{
    internal static class LayerGeometry {internal const double Tolerance=.001;}
    internal static class FlagTextFormat {internal const string NormalFamily="ARV_Флажок",CompactFamily="ARV_Флажок_0.85";}
    internal static class FixtureFiles {internal static bool Available=true;internal static bool Exists(string path){return Available;}}
}
