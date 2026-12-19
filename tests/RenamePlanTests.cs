using System;
using System.Collections.Generic;
using System.Linq;
using CopyViewsWithRename;
internal static class RenamePlanTests
{
    static int checks;
    static void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
    static RenameRow Row(string before, string after, string scope = "view") { return new RenameRow { Before = before, After = after, Scope = scope }; }
    static void Main()
    {
        Check(RenamePlan.Transform("АР_План_АР", "АР", "КР", "П_", "_Р") == "П_КР_План_КР_Р", "all matches and affixes");
        Check(RenamePlan.Transform("ААА", "А", "АА", "", "") == "АААААА", "non-recursive replacement");
        Check(RenamePlan.Transform("Ар_План", "АР", "КР", "", "") == "Ар_План", "case sensitive");
        Check(RenamePlan.Transform("01", "", "ignored", "АР-", "_Р") == "АР-01_Р", "affixes only");
        Check(RenamePlan.Transform(" A B ", " ", "", "", "") == "AB", "remove all matches");
        Check(RenamePlan.Transform(" A ", "", "", "", "") == " A ", "preserve spaces");
        var empty = new List<RenameRow>();
        Func<string, bool> valid = s => !s.Contains(":");
        var rows = new List<RenameRow> { Row("A", "AA"), Row("AA", "AAA") };
        RenamePlan.Validate(rows, empty, valid); Check(rows.All(r => r.Error == ""), "chain final names");
        rows = new List<RenameRow> { Row("A", "B"), Row("B", "A") };
        RenamePlan.Validate(rows, empty, valid); Check(rows.All(r => r.Error == ""), "swap final names");
        rows = new List<RenameRow> { Row("A", "Z"), Row("B", "z") };
        RenamePlan.Validate(rows, empty, valid); Check(rows.All(r => r.Error != ""), "duplicate selected");
        rows = new List<RenameRow> { Row("A", "B") };
        RenamePlan.Validate(rows, new[] { Row("B", "b") }, valid); Check(rows[0].Error != "", "occupied unselected");
        rows = new List<RenameRow> { Row("A", ""), Row("B", "  "), Row("C", "C:D") };
        RenamePlan.Validate(rows, empty, valid); Check(rows.All(r => r.Error != ""), "empty whitespace invalid chars");
        rows = new List<RenameRow> { Row("A", "Same", "sheet-name"), Row("B", "Same", "sheet-name") };
        RenamePlan.Validate(rows, new[] { Row("C", "Same", "sheet-name") }, valid); Check(rows.All(r => r.Error == ""), "repeated sheet names allowed");
        rows = new List<RenameRow> { Row("1", "2", "sheet-number") };
        RenamePlan.Validate(rows, new[] { Row("2", "2", "sheet-number") }, valid); Check(rows[0].Error != "", "occupied sheet number");
        rows = new List<RenameRow> { Row("1", "2", "sheet-number"), Row("A", "2", "view") };
        RenamePlan.Validate(rows, empty, valid); Check(rows.All(r => r.Error == ""), "separate namespaces");
        rows[0].After = ""; RenamePlan.Validate(rows, empty, valid); rows[0].After = "2"; RenamePlan.Validate(rows, empty, valid);
        Check(rows.All(r => r.Error == ""), "clear corrected errors");
        Console.WriteLine("PASS: " + checks + " rename behavior checks");
    }
}
