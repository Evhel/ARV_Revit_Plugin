using System;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace ARV.Common
{
    internal static class RoomFinishFlag
    {
        // Called inside the same transaction as the schedule calculation.
        internal static void Ensure(Document doc, string name)
        {
            var app = doc.Application;
            var roomCategory = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Rooms);
            Definition existing = null;
            ElementBinding binding = null;
            var iterator = doc.ParameterBindings.ForwardIterator();
            iterator.Reset();
            while (iterator.MoveNext())
            {
                if (iterator.Key.Name != name) continue;
                if (existing != null) throw new InvalidOperationException("Неоднозначный параметр «" + name + "».");
                existing = iterator.Key;
                binding = iterator.Current as ElementBinding;
            }
            if (existing != null)
            {
                if (!existing.GetDataType().Equals(SpecTypeId.Boolean.YesNo) || !(binding is InstanceBinding))
                    throw new InvalidOperationException("Параметр «" + name + "» должен быть параметром экземпляра с типом данных «Да/Нет».");
                if (binding.Categories.Contains(roomCategory)) return;
                var categories = app.Create.NewCategorySet();
                foreach (Category category in binding.Categories) categories.Insert(category);
                categories.Insert(roomCategory);
                if (!doc.ParameterBindings.ReInsert(existing, app.Create.NewInstanceBinding(categories)))
                    throw new InvalidOperationException("Не удалось привязать «" + name + "» к помещениям.");
                return;
            }

            // Use an isolated definition file and restore the user's Revit setting even on error.
            string previous = app.SharedParametersFilename;
            string temporary = Path.GetTempFileName();
            try
            {
                app.SharedParametersFilename = temporary;
                var file = app.OpenSharedParameterFile();
                if (file == null) throw new InvalidOperationException("Не удалось создать файл определений параметров.");
                var options = new ExternalDefinitionCreationOptions(name, SpecTypeId.Boolean.YesNo)
                {
                    GUID = new Guid(name == "ВО_Чистовая" ? "25bcac75-f12d-43e9-9b65-8936fad82979" : "1de59dd3-797c-450f-85b1-bb588c905d4c"),
                    UserModifiable = true
                };
                var definition = file.Groups.Create("ARV — ведомости отделки").Definitions.Create(options);
                var categories = app.Create.NewCategorySet();
                categories.Insert(roomCategory);
                if (!doc.ParameterBindings.Insert(definition, app.Create.NewInstanceBinding(categories), GroupTypeId.Data))
                    throw new InvalidOperationException("Не удалось создать параметр «" + name + "» для помещений.");
            }
            finally
            {
                try { app.SharedParametersFilename = previous; }
                finally { File.Delete(temporary); }
            }
        }

        internal static void Set(Element room, string name, bool present)
        {
            if (room.GetParameters(name).Count != 1)
                throw new InvalidOperationException("Элемент " + room.Id + ": неоднозначный параметр «" + name + "».");
            var parameter = RevitSupport.Require(room, name, StorageType.Integer);
            int value = present ? 1 : 0;
            if ((!parameter.HasValue || parameter.AsInteger() != value) && !parameter.Set(value))
                throw new InvalidOperationException("Не удалось записать «" + name + "» элемента " + room.Id + ".");
            if (!parameter.HasValue || parameter.AsInteger() != value)
                throw new InvalidOperationException("Revit не сохранил «" + name + "» элемента " + room.Id + ".");
        }
    }
}