using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARV.Productivity;

internal static class TemplateBatchSettingsTests
{
    private static int checks;
    private static void Check(bool ok, string label) { checks++; if (!ok) throw new Exception(label); }
    private static void Reject(Action action, string label)
    {
        try { action(); } catch (ArgumentException) { checks++; return; }
        throw new Exception("Accepted invalid input: " + label);
    }
    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "ARV-TemplateSettingsTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (string invalid in new[] { "", " ", ".rte", "..", ".", "A.", " A", "A ", "A.rte ", "../A", "A/B", "A\\B", "A:B", "A?B", "CON", "con.rte", "NUL.txt", "COM1", "LPT2.rte" })
                Reject(() => TemplateBatchSettings.OutputFileName(invalid), invalid);
            Check(TemplateBatchSettings.OutputFileName("АР_Шаблон") == "АР_Шаблон.rte", "Cyrillic base name");
            Check(TemplateBatchSettings.OutputFileName("AR.RTE") == "AR.rte", "Explicit RTE extension");
            string source = Path.Combine(root, "Модель.rvt");
            File.WriteAllText(source, "source remains unchanged");
            var settings = new TemplateBatchSettings { OutputFolder = root, Items = new List<TemplateBatchItem> { new TemplateBatchItem { SourcePath = source, TemplateName = "АР_Шаблон" } } };
            Check(settings.Validate().Single() == Path.Combine(root, "АР_Шаблон.rte"), "Destination mapping");
            settings.Items.Add(new TemplateBatchItem { SourcePath = source, TemplateName = "Other" });
            Reject(() => settings.Validate(), "duplicate source");
            string second = Path.Combine(root, "Other.rvt");
            File.WriteAllText(second, "second source");
            settings.Items[1] = new TemplateBatchItem { SourcePath = second, TemplateName = "ар_шаблон.RTE" };
            Reject(() => settings.Validate(), "case-insensitive duplicate destination");
            settings.Items.RemoveAt(1);
            settings.OutputFolder = Path.Combine(root, "missing");
            Reject(() => settings.Validate(), "missing folder");
            settings.OutputFolder = root;
            string path = Path.Combine(root, "settings.json");
            settings.Save(path);
            settings.Items[0].TemplateName = "Новое имя.rte";
            settings.Save(path);
            var read = TemplateBatchSettings.Load(path);
            Check(read.OutputFolder == root && read.Items.Single().SourcePath == source && read.Items.Single().TemplateName == "Новое имя.rte", "Settings round trip and replacement");
            Check(File.ReadAllText(source) == "source remains unchanged", "Source content unchanged");
            Check(!Directory.GetFiles(root, "*.tmp").Any(), "Temporary settings removed");
            File.WriteAllText(Path.Combine(root, "Новое имя.rte"), "existing template");
            Check(read.Validate().Count == 1, "Existing RTE is allowed");
            Check(TemplateBatchSettings.Load(Path.Combine(root, "absent.json")).Items.Count == 0, "First launch");
            Console.WriteLine("PASS: " + checks + " template settings and destination checks; no Revit session used.");
            return 0;
        }
        finally { Directory.Delete(root, true); }
    }
}
