using System;
using System.Collections.Generic;
namespace ARV.LayerFlag
{
    public sealed class ParameterChoice { public string Key { get; set; } public string Name { get; set; } }
    public sealed class MaterialChoice { public string Key { get; set; } public string Name { get; set; } public bool Excluded { get; set; } }
    public sealed class FlagSettings
    {
        public bool CompactText;
        public string ParameterKey = FlagDefaults.MaterialParameterKey;
        public HashSet<string> Excluded = new HashSet<string>(StringComparer.Ordinal);
    }
    public static class FlagDefaults
    {
        // GUID из предоставленного скриншота. Название параметра не участвует в поиске.
        public static readonly Guid MaterialNameGuid = new Guid("87ce1509-068e-400f-afab-75df889463c7");
        public static readonly string MaterialParameterKey = "guid:" + MaterialNameGuid.ToString("D");
    }
}
