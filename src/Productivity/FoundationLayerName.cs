using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ARV.Productivity
{
    internal static class FoundationLayerName
    {
        internal static string Create(string layer, double thicknessMm)
        {
            layer = (layer ?? "").Trim();
            if (layer.Length == 0) throw new ArgumentException("Введите имя слоя.");
            // Names must be valid in Revit and as the temporary RFA file name.
            if (layer.Any(c => char.IsControl(c) || "\\/:{}[]|;<>?`~*\"".IndexOf(c) >= 0))
                throw new ArgumentException("Имя слоя содержит недопустимые символы.");
            if (!(thicknessMm > 0) || double.IsInfinity(thicknessMm))
                throw new ArgumentException("Толщина должна быть положительным числом.");
            string name = "Подготовка_Слой_" + layer + "_" + thicknessMm.ToString("0.###############", CultureInfo.InvariantCulture);
            if (name.Length > 150) throw new ArgumentException("Сократите имя слоя до 100 символов.");
            return name;
        }

        internal static string Available(string name, IEnumerable<string> existing)
        {
            var names = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            string candidate = name;
            for (int index = 2; names.Contains(candidate); index++) candidate = name + "_" + index;
            return candidate;
        }
    }
}
