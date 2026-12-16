using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ARV.LayerFlag;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
internal static class LayerFlagFormulaTests
{
    private sealed class Evaluator
    {
        private readonly string text;private readonly IDictionary<string,double> variables;private int offset;
        public Evaluator(string text,IDictionary<string,double> variables){this.text=text;this.variables=variables;}
        private void Space(){while(offset<text.Length && char.IsWhiteSpace(text[offset]))offset++;}
        private bool Take(string value){Space();if(!text.Substring(offset).StartsWith(value,StringComparison.Ordinal))return false;offset+=value.Length;return true;}
        public double Read(){double value=Relation();Space();if(offset!=text.Length)throw new Exception("Unparsed formula: "+text.Substring(offset));return value;}
        private double Relation(){double a=Sum();if(Take(">"))return a>Sum()?1:0;if(Take("<"))return a<Sum()?1:0;if(Take("="))return a==Sum()?1:0;return a;}
        private double Sum(){double a=Product();while(true){if(Take("+"))a+=Product();else if(Take("-"))a-=Product();else return a;}}
        private double Product(){double a=Atom();while(true){if(Take("*"))a*=Atom();else if(Take("/"))a/=Atom();else return a;}}
        private double Atom()
        {
            Space();if(Take("(")){double v=Relation();if(!Take(")"))throw new Exception("Expected )");return v;}
            foreach(string function in new[]{"if","and","not"})
            {
                int start=offset;if(!Take(function+"(")){offset=start;continue;}
                var args=new List<double>{Relation()};while(Take(","))args.Add(Relation());if(!Take(")"))throw new Exception("Function )");
                return function=="if"?(args[0]!=0?args[1]:args[2]):function=="and"?(args.All(v=>v!=0)?1:0):(args[0]==0?1:0);
            }
            foreach(var variable in variables.OrderByDescending(v=>v.Key.Length))if(Take(variable.Key))return variable.Value;
            Space();int numberStart=offset;while(offset<text.Length && (char.IsDigit(text[offset]) || text[offset]=='.'))offset++;
            if(numberStart==offset)throw new Exception("Expected atom: "+text.Substring(offset));
            double number=double.Parse(text.Substring(numberStart,offset-numberStart),CultureInfo.InvariantCulture);Take("°");return number;
        }
    }
    private static double Value(string formula,Dictionary<string,double> vars)=>new Evaluator(formula,vars).Read();
    public static void Run(Action<bool,string> check)
    {
        const string position="Положение выноски";
        string angle="if(Положение выноски > 90, (Положение выноски - 90) * 1°, 0°)";
        string top="and(Справа, Положение выноски > 90)";
        string left="and(not(Справа), 90 < Положение выноски)";
        string bent="and(Изгиб стрелки, Положение выноски > 90)";
        foreach(int side in new[]{0,1})foreach(int bend in new[]{0,1})foreach(int p in new[]{0,1,2,3,89,90,91,92,180,270})
        {
            var vars=new Dictionary<string,double>{{position,p},{"Справа",side},{"Изгиб стрелки",bend}};
            vars[FlagFormulaRules.Selector]=Value(FlagFormulaRules.SelectorFormula(position),vars);
            foreach(string formula in new[]{angle,top,left,bent})
            {
                double expected=Value(formula,vars);
                if(p==90)expected=formula==angle?0:formula==top?side:formula==left?1-side:bend;
                check(Math.Abs(Value(FlagFormulaRules.Repair(formula,position),vars)-expected)<1e-9,"formula boundary keeps exact arithmetic and correct side/bend at "+p+" / "+side+" / "+bend);
            }
        }
        check(FlagFormulaRules.Repair(angle,position).Contains("(Положение выноски - 90)"),"actual angle arithmetic is never replaced by 91");
        var repaired=FlagFormulaRules.Repair(angle,position);
        check(FlagFormulaRules.Repair(repaired,position)==repaired,"formula repair is idempotent");
        check(FlagFormulaRules.Repair("Положение выноски + 12",position)=="Положение выноски + 12","unrelated arithmetic is untouched");
        check(FlagFormulaRules.Repair("\"Положение выноски > 90\"",position)=="\"Положение выноски > 90\"","quoted annotation text is untouched");
        check(FlagFormulaRules.Repair("ДругоеПоложение выноски > 90",position)=="ДругоеПоложение выноски > 90","partial parameter name is not matched");
        foreach(double length in new[]{3.0,1.0,0.2})foreach(var direction in new[]{new Point2(1,0),new Point2(-1,0),new Point2(0,1),new Point2(0,-1)})
        {
            var rear=direction*-1;var side=new Point2(-direction.Y,direction.X);var start=rear*length;
            var lines=new[]{new Segment2(new Point2(0,0),start),new Segment2(new Point2(0,0),rear+side*0.5),new Segment2(new Point2(0,0),rear-side*0.5),new Segment2(start,start+rear*15),new Segment2(start,start+side*4)};
            var shape=ArrowGeometry.Find(lines,0.001,direction,length);
            check(shape!=null && Math.Abs(shape.StemLength-length)<1e-8 && shape.Direction.Dot(direction)>0.999999,"short arrow remains recognizable below 5 mm and below head depth: "+length);
        }
        var doc=new Document();var wall=new Wall{Id=new ElementId(1)};doc.Elements[1]=wall;
        var ui=new UIDocument{Document=doc};ui.Selection.First=new Reference{ElementId=wall.Id};ui.Selection.Multiple=new[]{ui.Selection.First};
        ui.Selection.SetPicks(ui.Selection.First);var selected=FlagSelection.Pick(ui);
        check(selected.Count==1 && ui.Selection.Initial.Count==1 && ui.Selection.PickTypes.All(t=>t==ObjectType.Element),"single element uses whole-element selection without repeated first click");
        ui.Selection.SetPicks();
        check(FlagSelection.Pick(ui).Count==0,"Esc before selecting an element cancels creation without stale sources");
        var hostFilter=new HostFilter(wall);var link=new RevitLinkInstance{LinkedDocument=new Document()};
        check(!hostFilter.AllowElement(link) && hostFilter.AllowElement(wall),"whole-host selection cannot accidentally pick entire RVT link");
        check(!new HostFilter(wall).AllowReference(new Reference{ElementId=wall.Id},new XYZ(0,0,0)),"whole-element filter does not request face references");
    }
}
