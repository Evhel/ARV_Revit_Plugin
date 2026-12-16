using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
// Minimal API doubles for the actual parameter resolver and filter builder.
public class ElementId { public int Value;public ElementId(int n){Value=n;}public override bool Equals(object o)=>(o as ElementId)?.Value==Value;public override int GetHashCode()=>Value; }
public class ParameterElement { public string Name;public ElementId Id; }
public class Document { public List<ParameterElement> Parameters=new List<ParameterElement>(); }
public class FilteredElementCollector:IEnumerable<ParameterElement>
{
    Document doc;public FilteredElementCollector(Document d){doc=d;}public FilteredElementCollector OfClass(Type t)=>this;
    public IEnumerator<ParameterElement> GetEnumerator()=>doc.Parameters.GetEnumerator();IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
}
public class FilterRule { public ElementId Id;public object Value;public bool Matches(Dictionary<int,object> p)=>p.ContainsKey(Id.Value)&&Equals(p[Id.Value],Value); }
public static class ParameterFilterRuleFactory
{
    public static FilterRule CreateEqualsRule(ElementId id,int n)=>new FilterRule{Id=id,Value=n};
    public static FilterRule CreateEqualsRule(ElementId id,string s,bool exact)=>new FilterRule{Id=id,Value=s};
}
public abstract class ElementFilter { public abstract bool Matches(Dictionary<int,object> p); }
public class ElementParameterFilter:ElementFilter
{
    List<FilterRule> rules;public ElementParameterFilter(FilterRule r){rules=new List<FilterRule>{r};}public ElementParameterFilter(List<FilterRule> r){rules=r;}
    public override bool Matches(Dictionary<int,object> p)=>rules.All(r=>r.Matches(p));
}
public class LogicalOrFilter:ElementFilter
{
    ElementFilter a,b;public LogicalOrFilter(ElementFilter x,ElementFilter y){a=x;b=y;}public override bool Matches(Dictionary<int,object> p)=>a.Matches(p)||b.Matches(p);
}
public static class Tests
{
    static int count;static void Check(bool b,string message){count++;if(!b)throw new Exception(message);}
    public static void Main()
    {
        var f=new ElementId(1);var c=new ElementId(2);var h=new ElementId(3);
        var native=new Dictionary<int,object>{{3,"K-1"}};
        Check(Probe.Rule(null,null,h,"K-1").Matches(native),"No custom parameters: native host matches");
        Check(!Probe.Rule(null,null,h,"K-2").Matches(native),"Wrong host does not match");
        Check(Probe.Rule(f,null,h,"K-1").Matches(native),"Only family flag: native fallback");
        Check(Probe.Rule(null,c,h,"K-1").Matches(native),"Only custom mark: native fallback");
        Check(Probe.Rule(f,c,h,"K-1").Matches(new Dictionary<int,object>{{1,0},{3,"K-1"}}),"Existing native branch preserved");
        Check(Probe.Rule(f,c,h,"K-1").Matches(new Dictionary<int,object>{{1,1},{2,"K-1"},{3,"Other"}}),"Existing family branch preserved");
        Check(!Probe.Rule(f,c,h,"K-1").Matches(new Dictionary<int,object>{{1,1},{2,"Other"},{3,"K-1"}}),"Family branch does not use native mark");
        var doc=new Document();var probe=new Probe{Doc=doc};var common=new List<ElementId>{f};
        Check(probe.Find("Flag",common)==null,"Absent parameter is optional");
        doc.Parameters.Add(new ParameterElement{Name="Flag",Id=f});doc.Parameters.Add(new ParameterElement{Name="Flag",Id=c});
        Check(probe.Find("Flag",common).Equals(f),"Same-name non-filterable parameter ignored");
        common.Add(c);Check(probe.Find("Flag",common)==null,"Ambiguous filterable parameters are not chosen arbitrarily");
        Console.WriteLine("Rebar host parameter regression: "+count+" checks passed (API doubles).");
    }
}
