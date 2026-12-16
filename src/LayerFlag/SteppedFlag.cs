using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.Common;
namespace ARV.LayerFlag
{
    internal static class SteppedFlag
    {
        public const string GroupPrefix="ARV_Флажок_строки_";
        public static void Remove(Document doc,Element flag)
        {
            var group=flag as Group;var type=group?.GroupType;
            doc.Delete(flag.Id);doc.Regenerate();
            if(type!=null && type.Name.StartsWith(GroupPrefix,StringComparison.Ordinal) && !type.Groups.Cast<Group>().Any())doc.Delete(type.Id);
        }
    }
}
