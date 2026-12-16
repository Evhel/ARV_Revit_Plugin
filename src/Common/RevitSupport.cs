using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ARV.Common
{
    public class ProjectCommandAvailability : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication app, CategorySet categories)
        {
            var doc = app.ActiveUIDocument?.Document;
            // Availability вызывается вне команды: временный IsReadOnly здесь не должен выключать кнопки.
            // Проверка возможности изменения остаётся в TryProject при запуске команды.
            return doc != null && !doc.IsFamilyDocument;
        }
    }

    public static class RevitSupport
    {
#if REVIT2024
        public const string TargetYear = "2024";
#else
        public const string TargetYear = "2022";
#endif

        public static bool TryProject(ExternalCommandData data, out UIDocument uidoc, out Document doc)
        {
            uidoc = data.Application.ActiveUIDocument;
            doc = uidoc?.Document;
            if (doc != null && !doc.IsFamilyDocument && !doc.IsReadOnly) return true;
            TaskDialog.Show("ARV", "Откройте проект Revit, доступный для редактирования.");
            return false;
        }

        public static string Text(Parameter parameter)
        {
            if (parameter == null || !parameter.HasValue) return "";
            return parameter.StorageType == StorageType.String ? parameter.AsString() ?? "" : parameter.AsValueString() ?? "";
        }

        public static Parameter Require(Element element, string name, StorageType storage)
        {
            var parameter = element.LookupParameter(name);
            if (parameter == null || parameter.IsReadOnly || parameter.StorageType != storage)
                throw new InvalidOperationException($"Элемент {element.Id}: параметр «{name}» отсутствует, заблокирован или имеет неверный тип данных.");
            return parameter;
        }

        public static void SetText(Element element, string name, string value)
        {
            var parameter = Require(element, name, StorageType.String);
            if (parameter.AsString() != value && !parameter.Set(value))
                throw new InvalidOperationException($"Не удалось записать «{name}» элемента {element.Id}.");
        }

        public static void SetNumber(Element element, string name, double value)
        {
            var parameter = Require(element, name, StorageType.Double);
            if (Math.Abs(parameter.AsDouble() - value) > 1e-10 && !parameter.Set(value))
                throw new InvalidOperationException($"Не удалось записать «{name}» элемента {element.Id}.");
        }

        public static void Commit(Transaction transaction)
        {
            if (transaction.Commit() != TransactionStatus.Committed)
                throw new InvalidOperationException("Revit не подтвердил изменения. Операция не завершена.");
        }
    }

    // Revit 2024 uses Int64 IDs. The 2022 build retains its original numeric types.
    internal static class ElementIds
    {
#if REVIT2024
        internal static long GetIdValue(this ElementId id) => id.Value;
        internal static ElementId Create(long value) => new ElementId(value);
        internal static FilterRule StringEquals(ElementId id, string value, bool caseSensitive) => ParameterFilterRuleFactory.CreateEqualsRule(id, value);
        internal static FilterRule StringBegins(ElementId id, string value, bool caseSensitive) => ParameterFilterRuleFactory.CreateBeginsWithRule(id, value);
        internal static SlabShapeEditor ShapeEditor(Floor floor) => floor.GetSlabShapeEditor();
#else
        internal static int GetIdValue(this ElementId id) => id.IntegerValue;
        internal static ElementId Create(long value) => new ElementId(checked((int)value));
        internal static FilterRule StringEquals(ElementId id, string value, bool caseSensitive) => ParameterFilterRuleFactory.CreateEqualsRule(id, value, caseSensitive);
        internal static FilterRule StringBegins(ElementId id, string value, bool caseSensitive) => ParameterFilterRuleFactory.CreateBeginsWithRule(id, value, caseSensitive);
        internal static SlabShapeEditor ShapeEditor(Floor floor) => floor.SlabShapeEditor;
#endif
        internal static ElementId Create(BuiltInCategory value) => new ElementId(value);
        internal static ElementId Create(BuiltInParameter value) => new ElementId(value);
    }
}
