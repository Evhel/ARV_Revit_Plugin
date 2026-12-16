using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    // Состав читается в документе источника; положение вычисляется в текущем проекте.
    internal sealed class FlagSource
    {
        public Document Document { get; private set; }
        public Element Element { get; private set; }
        public RevitLinkInstance Link { get; private set; }
        public Transform Transform => Link == null ? Autodesk.Revit.DB.Transform.Identity : Link.GetTotalTransform();
        public string Key => Link == null ? Element.UniqueId : LinkedKey(Link.UniqueId, Element.UniqueId);
        public FlagSource(Document document, Element element, RevitLinkInstance link = null)
        { Document = document; Element = element; Link = link; }
        // Base64 не содержит '|'; старые записи с обычным UniqueId остаются читаемыми.
        public static string LinkedKey(string linkId, string elementId) => "link|" + Encode(linkId) + "|" + Encode(elementId);
        private static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        public static IEnumerable<RevitLinkInstance> Links(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>().OrderBy(l => l.UniqueId, StringComparer.Ordinal);
        public static FlagSource FromReference(Document doc, Reference reference)
        {
            var element = doc.GetElement(reference.ElementId);
            var link = element as RevitLinkInstance;
            if (link == null) return new FlagSource(doc, element);
            var linked = link.GetLinkDocument();
            if (linked == null) throw new InvalidOperationException("Связь не загружена: " + link.Name);
            return new FlagSource(linked, linked.GetElement(reference.LinkedElementId), link);
        }
        public static FlagSource Resolve(Document doc, string key)
        {
            FlagSource source;
            if (key.StartsWith("link|", StringComparison.Ordinal))
            {
                var parts = key.Split('|');
                if (parts.Length != 3) throw new InvalidOperationException("Повреждён адрес элемента связи.");
                string linkId, elementId;
                try { linkId = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1])); elementId = Encoding.UTF8.GetString(Convert.FromBase64String(parts[2])); }
                catch (FormatException) { throw new InvalidOperationException("Повреждён адрес элемента связи."); }
                var link = doc.GetElement(linkId) as RevitLinkInstance;
                if (link == null) throw new InvalidOperationException("Исходная связь удалена: " + linkId);
                var linked = link.GetLinkDocument();
                if (linked == null) throw new InvalidOperationException("Связь не загружена: " + link.Name);
                source = new FlagSource(linked, linked.GetElement(elementId), link);
            }
            else source = new FlagSource(doc, doc.GetElement(key));
            if (!LayerGeometry.Supported(source.Element)) throw new InvalidOperationException("Исходный элемент удалён или больше не поддерживается: " + key);
            return source;
        }
    }
}
