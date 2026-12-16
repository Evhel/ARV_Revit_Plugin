using System;
using System.Collections.Generic;
using System.Linq;
namespace ARV.Productivity
{
    public sealed class FloorNumberItem
    {public string Id {get;set;} public string Type {get;set;} public string Number {get;set;}}
    public static class FloorNumberLists
    {
        private static IEnumerable<string> Numbers(string value)=>(value??"").Split(new[]{',',';','\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(n=>n.Trim()).Where(n=>n.Length>0);
        public static Dictionary<string,string> Build(IEnumerable<FloorNumberItem> floors)
        {
            var result=new Dictionary<string,string>();
            var prepared=floors.Select(f=>new {Floor=f,Tokens=Numbers(f.Number).ToArray()}).Where(f=>f.Tokens.Length>0);
            foreach(var group in prepared.GroupBy(f=>f.Floor.Type,StringComparer.Ordinal))
            {
                var numbers=group.SelectMany(f=>f.Tokens).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                numbers.Sort(ToolMath.CompareValues);string text=string.Join(", ",numbers);
                foreach(var floor in group)result[floor.Floor.Id]=text;
            }
            return result;
        }
    }
    public sealed class FloorScheduleCatalog
    {
        public List<WFChoice> Levels {get;set;}=new List<WFChoice>();
        public List<WFParameter> Sources {get;set;}=new List<WFParameter>();
        public List<WFParameter> Targets {get;set;}=new List<WFParameter>();
    }
    public sealed class FloorScheduleOptions
    {public int Scope;public string LevelUid;public WFParameter Source;public WFParameter Target;}
}