using System;
using System.Collections.Generic;
using System.Linq;

namespace CopyViewsWithRename
{
    // Plain text planning shared by the preview, execution and tests.
    internal static class RenamePlan
    {
        internal static string Transform(string source, string find, string replacement, string prefix, string suffix)
        {
            return prefix + (string.IsNullOrEmpty(find) ? source : source.Replace(find, replacement)) + suffix;
        }

        internal static void Validate(IList<RenameRow> rows, IEnumerable<RenameRow> occupied, Func<string, bool> validName)
        {
            foreach (var row in rows) row.Error = "";
            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.After)) row.Error = "Пустое значение";
                else if (!validName(row.After)) row.Error = "Недопустимые символы";
            }
            // Sheet names may repeat; view names and sheet numbers must be unique.
            var reserved = new HashSet<string>(occupied.Where(x => x.Scope != "sheet-name").Select(x => Key(x)), StringComparer.OrdinalIgnoreCase);
            foreach (var group in rows.Where(x => x.Scope != "sheet-name").GroupBy(Key, StringComparer.OrdinalIgnoreCase))
                if (group.Count() > 1 || reserved.Contains(group.Key))
                    foreach (var row in group) row.Error = "Значение уже используется";
        }

        private static string Key(RenameRow row) { return row.Scope + "\n" + row.After; }
    }

    public sealed class RenameRow
    {
        public string Kind { get; set; }
        public string Before { get; set; }
        public string After { get; set; }
        public string Error { get; set; }
        internal string Scope { get; set; }
    }
}
