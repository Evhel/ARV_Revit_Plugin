using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    // Выполняется только Revit при пользовательской команде, в транзакции семейства.
    internal static class FlagFamilyRepair
    {
        private sealed class Sample
        {
            public FamilyType Type;
            public int Right, Bend;
            public double ExpectedAngle;
            public int[] Corners;
        }
        private static FamilyParameter Find(FamilyManager manager, string english, bool required = true)
        {
            string russian; FlagFamily.Names.TryGetValue(english, out russian);
            var parameter = manager.Parameters.Cast<FamilyParameter>().SingleOrDefault(p => p.Definition.Name == (russian ?? english))
                ?? manager.Parameters.Cast<FamilyParameter>().SingleOrDefault(p => p.Definition.Name == english);
            if (parameter == null && required) throw new InvalidOperationException("В семействе отсутствует параметр «" + (russian ?? english) + "».");
            return parameter;
        }
        private static double Delta(double angle) => Math.Atan2(Math.Sin(angle), Math.Cos(angle));
        public static void Apply(Document doc, string folder)
        {
            var manager = doc.FamilyManager;
            var position = Find(manager, "Leader Position");
            var right = Find(manager, "Right"); var bend = Find(manager, "Bend", false);
            var angle = Find(manager, "Angle");
            var corners = new[]{"Right Bottom","Right Top","Left Bottom","Left Top","Bend Left Bottom","Bend Left Top","Bend_Right Top","Bend_Right_Bottom"}
                .Select(name => Find(manager, name, false)).Where(p => p != null).ToArray();
            var parameters = manager.Parameters.Cast<FamilyParameter>().ToList();
            File.WriteAllLines(Path.Combine(folder, "Формулы_до.txt"), parameters.Select(p => p.Definition.Name + " = " + (p.Formula ?? "(без формулы)")));
            var changes = parameters.Where(p => p.Definition.Name != FlagFormulaRules.Selector && !string.IsNullOrWhiteSpace(p.Formula))
                .Select(p => new { Parameter=p, Before=p.Formula, After=FlagFormulaRules.Repair(p.Formula, position.Definition.Name) }).Where(c => c.Before != c.After).ToList();
            if (changes.Count == 0) throw new InvalidOperationException("Не найдены условия положения выноски для исправления границы 90. Формулы сохранены: " + Path.Combine(folder,"Формулы_до.txt"));
            var originalType = manager.CurrentType;
            var samples = new List<Sample>();
            var saved = new List<Tuple<FamilyType,int,int,int>>();
            foreach (FamilyType type in manager.Types)
            {
                manager.CurrentType = type;
                saved.Add(Tuple.Create(type,type.AsInteger(position) ?? 0,type.AsInteger(right) ?? 0,bend == null ? 0 : type.AsInteger(bend) ?? 0));
                foreach (int side in new[]{0,1}) foreach (int bent in bend == null ? new[]{0} : new[]{0,1})
                {
                    manager.Set(right,side); if (bend != null) manager.Set(bend,bent);
                    manager.Set(position,91); doc.Regenerate();
                    double a = type.AsDouble(angle) ?? double.NaN;
                    var flags = corners.Select(p => type.AsInteger(p) ?? 0).ToArray();
                    manager.Set(position,92); doc.Regenerate();
                    double b = type.AsDouble(angle) ?? double.NaN;
                    double expected = a-Delta(b-a);
                    if (double.IsNaN(expected) || double.IsInfinity(expected) || Math.Abs(Math.Sin(2*expected)) > 1e-7)
                        throw new InvalidOperationException("Исходная формула не даёт точного осевого угла на границе 90. Формулы: " + Path.Combine(folder,"Формулы_до.txt"));
                    samples.Add(new Sample { Type=type,Right=side,Bend=bent,ExpectedAngle=expected,Corners=flags });
                }
            }
            Restore(doc,manager,position,right,bend,saved,originalType);
            // Во время смены определений держим все типы в исходном устойчивом
            // положении 91. Граница 90 проверяется только после записи всех формул.
            foreach (var state in saved) { manager.CurrentType=state.Item1; manager.Set(position,91); }
            manager.CurrentType=originalType; doc.Regenerate();
            var selector = parameters.SingleOrDefault(p => p.Definition.Name == FlagFormulaRules.Selector)
                ?? manager.AddParameter(FlagFormulaRules.Selector,GroupTypeId.Constraints,SpecTypeId.Int.Integer,position.IsInstance);
            manager.SetFormula(selector,FlagFormulaRules.SelectorFormula(position.Definition.Name));
            foreach (var change in changes) manager.SetFormula(change.Parameter,change.After);
            // Проверяем границу для каждой стороны, изгиба и типа, не меняя исходные значения.
            foreach (var sample in samples)
            {
                manager.CurrentType=sample.Type; manager.Set(right,sample.Right); if (bend != null) manager.Set(bend,sample.Bend);
                manager.Set(position,90); doc.Regenerate();
                double actual = sample.Type.AsDouble(angle) ?? double.NaN;
                if (double.IsNaN(actual) || double.IsInfinity(actual) || Math.Abs(Delta(actual-sample.ExpectedAngle)) > 1e-7 || !corners.Select(p=>sample.Type.AsInteger(p) ?? 0).SequenceEqual(sample.Corners))
                    throw new InvalidOperationException("Семейство не подтвердило точную границу 90 для стороны/изгиба. Исходный проект не изменён. Формулы: " + Path.Combine(folder,"Формулы_до.txt"));
            }
            Restore(doc,manager,position,right,bend,saved,originalType);
            File.WriteAllLines(Path.Combine(folder,"Формулы_после.txt"),changes.Select(c=>c.Parameter.Definition.Name+"\nДО: "+c.Before+"\nПОСЛЕ: "+c.After));
        }
        private static void Restore(Document doc,FamilyManager manager,FamilyParameter position,FamilyParameter right,FamilyParameter bend,IEnumerable<Tuple<FamilyType,int,int,int>> saved,FamilyType original)
        {
            foreach (var state in saved)
            {
                manager.CurrentType=state.Item1; manager.Set(position,state.Item2); manager.Set(right,state.Item3); if (bend != null) manager.Set(bend,state.Item4);
            }
            manager.CurrentType=original; doc.Regenerate();
        }
    }
}
