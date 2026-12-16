using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace ARV.Productivity
{
    [DataContract]
    public sealed class TemplateBatchItem
    {
        [DataMember] public string SourcePath { get; set; }
        [DataMember] public string TemplateName { get; set; }
        public string SourceName { get { return Path.GetFileName(SourcePath); } }
    }

    [DataContract]
    public sealed class TemplateBatchSettings
    {
        [DataMember] public string OutputFolder { get; set; }
        [DataMember] public List<TemplateBatchItem> Items { get; set; } = new List<TemplateBatchItem>();

#if REVIT2024
        private const string SettingsVersion = "Revit2024";
#else
        private const string SettingsVersion = "Revit2022";
#endif
        public static string SettingsPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ARV", SettingsVersion, "ModelsToTemplates.json"); }
        }

        public static TemplateBatchSettings Load(string path)
        {
            if (!File.Exists(path)) return new TemplateBatchSettings();
            using (var stream = File.OpenRead(path))
            {
                var settings = (TemplateBatchSettings)new DataContractJsonSerializer(typeof(TemplateBatchSettings)).ReadObject(stream);
                if (settings == null) throw new InvalidDataException("Файл настроек пуст.");
                settings.Items = settings.Items ?? new List<TemplateBatchItem>();
                if (settings.Items.Any(i => i == null || string.IsNullOrWhiteSpace(i.SourcePath)))
                    throw new InvalidDataException("В настройках есть строка без исходной модели.");
                return settings;
            }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = File.Create(temporary))
                    new DataContractJsonSerializer(typeof(TemplateBatchSettings)).WriteObject(stream, this);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        public static string OutputFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Введите имя шаблона для каждой модели.");
            // Accept either a base name or an explicit .rte; never accept a path.
            string stem = name.EndsWith(".rte", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
            if (string.IsNullOrWhiteSpace(stem) || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || stem.EndsWith(".") || stem.EndsWith(" ") || stem.StartsWith(" "))
                throw new ArgumentException("Недопустимое имя шаблона: «" + name + "».");
            if (Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\.|$)", RegexOptions.IgnoreCase))
                throw new ArgumentException("Зарезервированное имя Windows: «" + name + "».");
            if (stem.Length > 240) throw new ArgumentException("Сократите имя шаблона: «" + name + "».");
            return stem + ".rte";
        }

        public List<string> Validate()
        {
            if (Items == null || Items.Count == 0) throw new ArgumentException("Добавьте файлы моделей Revit (.rvt).");
            if (string.IsNullOrWhiteSpace(OutputFolder) || !Path.IsPathRooted(OutputFolder) || !Directory.Exists(OutputFolder))
                throw new ArgumentException("Выберите существующую папку для шаблонов.");
            var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new List<string>();
            foreach (var item in Items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.SourcePath) || !Path.IsPathRooted(item.SourcePath) || !File.Exists(item.SourcePath) || !string.Equals(Path.GetExtension(item.SourcePath), ".rvt", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Исходный RVT не найден: " + item?.SourcePath);
                if (!sources.Add(Path.GetFullPath(item.SourcePath))) throw new ArgumentException("Модель добавлена дважды: " + item.SourceName);
                string path = Path.GetFullPath(Path.Combine(OutputFolder, OutputFileName(item.TemplateName)));
                if (path.Length > 250) throw new ArgumentException("Сократите путь к шаблону: " + path);
                if (!destinations.Add(path)) throw new ArgumentException("Имена шаблонов должны различаться: " + item.TemplateName);
                if (Directory.Exists(path)) throw new ArgumentException("Вместо файла существует папка: " + path);
                paths.Add(path);
            }
            return paths;
        }
    }
}
