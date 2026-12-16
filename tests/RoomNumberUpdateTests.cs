using System;
using System.Collections.Generic;
using ARV.Productivity;
internal static class RoomNumberUpdateTests
{
    private static int count;
    private static void Check(bool condition,string label){if(!condition)throw new Exception(label);count++;}
    public static void Main()
    {
        var rooms=new Dictionary<string,RoomNumberSource>{
            {"room-A",new RoomNumberSource{Number="102",Placed=true}},
            {"room-B",new RoomNumberSource{Number="101",Placed=true}},
            {"not-placed",new RoomNumberSource{Number="103",Placed=false}},
            {"empty",new RoomNumberSource{Number="",Placed=true}},
            {"spaces",new RoomNumberSource{Number=" \t",Placed=true}},
            {"null-number",new RoomNumberSource{Number=null,Placed=true}},
            {"text",new RoomNumberSource{Number="Пм-1.02",Placed=true}}
        };
        string number;
        Check(RoomNumberUpdateLogic.Resolve("room-A",rooms,out number)==null&&number=="102","renumber room A by identity");
        Check(RoomNumberUpdateLogic.Resolve("room-B",rooms,out number)==null&&number=="101","swapped numbers do not cascade");
        foreach(var uid in new[]{null,""," ","deleted","not-placed","empty","spaces","null-number","101"})
            Check(RoomNumberUpdateLogic.Resolve(uid,rooms,out number)!=null&&number==null,"unresolvable room skipped: "+uid);
        Check(RoomNumberUpdateLogic.Resolve("text",rooms,out number)==null&&number=="Пм-1.02","text number preserved exactly");
        Check(RoomNumberUpdateLogic.Resolve("room-A",rooms,out number)==null&&number=="102","repeat does not alter room source");
        // Another room reuses the deleted room's number: it must never replace the stored identity.
        rooms.Add("new-room",new RoomNumberSource{Number="103",Placed=true});
        Check(RoomNumberUpdateLogic.Resolve("deleted",rooms,out number)!=null&&number==null,"deleted source not replaced by reused number");
        Console.WriteLine("PASS: "+count+" room-number identity and skip checks.");
    }
}
