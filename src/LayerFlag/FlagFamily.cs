using ARV.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    internal sealed class TextStyleInfo
    {
        public string Font;
        public double Size, WidthScale;
        public int Bold, Italic;
    }
    internal sealed class PreparedFamily
    {
        public FamilySymbol Symbol;
        public bool CompactText;
        public List<TextStyleInfo> Fonts;
    }
    internal static class FlagFamily
    {
        public const string FamilyName = FlagTextFormat.NormalFamily;
        private const string Marker = "ARV_Версия формул";
        private const string Version = "1.11.0"; // Версия подготовки RFA, независимая от версии DLL.
        public static void EnsureLoaded(Document doc)
        {
            var names=new[]{FlagTextFormat.NormalFamily,FlagTextFormat.CompactFamily};
            var loaded=new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
                .Where(f=>f.FamilyCategory?.Id.GetIdValue()==(int)BuiltInCategory.OST_GenericAnnotation).Select(f=>f.Name),StringComparer.Ordinal);
            var missing=names.Where(n=>!loaded.Contains(n)).ToList();if(missing.Count==0)return;
            string folder=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(FlagFamily).Assembly.Location),"Families");
            foreach(var name in missing)if(!System.IO.File.Exists(System.IO.Path.Combine(folder,name+".rfa")))
                throw new InvalidOperationException("Не найдено семейство флажка: "+System.IO.Path.Combine(folder,name+".rfa"));
            using(var tx=new Transaction(doc,"ARV — Загрузить семейства флажка"))
            {
                tx.Start();
                foreach(var name in missing)
                {
                    Family family;
                    if(!doc.LoadFamily(System.IO.Path.Combine(folder,name+".rfa"),out family)||family==null||family.Name!=name||family.FamilyCategory?.Id.GetIdValue()!=(int)BuiltInCategory.OST_GenericAnnotation)
                        throw new InvalidOperationException("Не удалось загрузить семейство «"+name+"».");
                }
                ARV.Common.RevitSupport.Commit(tx);
            }
        }
        internal static readonly Dictionary<string,string> Names = new Dictionary<string,string>(StringComparer.Ordinal)
        {
            {"Right","Справа"},{"Left","Слева"},{"Leader Position","Положение выноски"},
            {"L arrow","Длина стрелки"},{"Width","Ширина столбца"},{"Row Count","Количество строк"},{"Row Height","Высота строки"},
            {"Black line","Показать засечку"},{"L black line","Длина засечки"},{"Bend","Изгиб стрелки"},{"L bend","Длина изгиба"},
            {"Layers Construction","Наименования слоёв"},{"Layers Thickness","Толщины слоёв"},
            {"Note (On)","Показать примечание"},{"Note","Примечание"},{"Use Material description","Использовать описание материала"},
            {"Bend Left Bottom","Изгиб слева снизу"},{"Bend Left Top","Изгиб слева сверху"},
            {"Bend_Right Top","Изгиб справа сверху"},{"Bend_Right_Bottom","Изгиб справа снизу"},
            {"Host","Основа"},{"H","Высота блока"},{"Angle","Угол стрелки"},{"Calculated angle","Расчётный угол"},
            {"Right Bottom","Справа снизу"},{"Right Top","Справа сверху"},{"Left Bottom","Слева снизу"},{"Left Top","Слева сверху"},
            {"#_Row Count","Количество промежуточных строк"},{"Note Position","Положение примечания"},
            {"Row","Показать первую строку"},{"Height","Высота шага"},{"Row 2","Показать вторую строку"}
        };
        public static Parameter Parameter(Element element, string english, StorageType storage, bool required = true)
        {
            string russian; Parameter p = null;
            if (Names.TryGetValue(english, out russian)) p = element.LookupParameter(russian);
            p = p ?? element.LookupParameter(english);
            if (p == null || p.IsReadOnly || p.StorageType != storage)
            {
                if (!required) return null;
                throw new InvalidOperationException("В семействе флажка недоступен параметр «" + (russian ?? english) + "».");
            }
            return p;
        }
        private static List<TextStyleInfo> Fonts(Document familyDoc)
        {
            var styles = new List<TextStyleInfo>();
            var texts = new FilteredElementCollector(familyDoc).OfClass(typeof(TextElement)).Cast<TextElement>().ToList();
            // Метки и размещённые текстовые заметки используют разные типы.
            // Не берём неиспользуемые крупные стили семейства и обычные заметки,
            // если есть метки, которыми выводятся параметры флажка.
            var labels = texts.Where(t => !(t is TextNote)).ToList();
            foreach (var type in (labels.Count > 0 ? labels : texts).Select(t => t.GetTypeId()).GroupBy(id => id.GetIdValue()).Select(g => familyDoc.GetElement(g.First())).Where(t => t != null))
            {
                var size = type.get_Parameter(BuiltInParameter.TEXT_SIZE); var font = type.get_Parameter(BuiltInParameter.TEXT_FONT);
                if (size == null || font == null || size.AsDouble() <= 0 || string.IsNullOrWhiteSpace(font.AsString())) continue;
                styles.Add(new TextStyleInfo { Font=font.AsString(), Size=size.AsDouble(), WidthScale=type.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE)?.AsDouble() ?? 1,
                    Bold=type.get_Parameter(BuiltInParameter.TEXT_STYLE_BOLD)?.AsInteger() ?? 0, Italic=type.get_Parameter(BuiltInParameter.TEXT_STYLE_ITALIC)?.AsInteger() ?? 0 });
            }
            if (styles.Count == 0) throw new InvalidOperationException("Не удалось прочитать шрифт подписей семейства Flag.rfa.");
            return styles;
        }
        public static PreparedFamily GetLoaded(Document doc, bool compact = false, string familyName = null)
        {
            familyName = familyName ?? FlagTextFormat.FamilyName(compact);
            var existing = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
                .SingleOrDefault(f => f.Name == familyName && f.FamilyCategory?.Id.GetIdValue() == (int)BuiltInCategory.OST_GenericAnnotation);
            if (existing == null) throw new InvalidOperationException("Не найдено загруженное семейство «" + familyName + "».");
            var symbol = Symbol(doc, existing);
            if (familyName == FlagTextFormat.LegacyFamily && symbol.LookupParameter(Marker)?.AsString() != Version) throw new InvalidOperationException("Загрузите семейство ARV_Флажок_2.rfa из комплекта 1.12.1 с заменой существующей версии. Нужны формулы семейства 1.11.0; плагин их не изменяет.");
            // Только чтение шрифтов меток: без транзакций, сохранения и перезагрузки семейства.
            var edited = doc.EditFamily(existing);
            try
            {
                var fonts = Fonts(edited);
                foreach (var font in fonts) FlagTextFormat.NormalWidthScale(font.WidthScale, compact);
                return new PreparedFamily { Symbol=symbol, Fonts=fonts, CompactText=compact };
            }
            finally { edited.Close(false); }
        }
        private static FamilySymbol Symbol(Document doc, Family family)
        {
            var symbol = family.GetFamilySymbolIds().Select(doc.GetElement).Cast<FamilySymbol>().SingleOrDefault(s=>s.Name=="Layers Composition");
            if (symbol == null || family.FamilyPlacementType != FamilyPlacementType.ViewBased) throw new InvalidOperationException("Нужна типовая аннотация Flag с типом Layers Composition.");
            return symbol;
        }
    }
}
