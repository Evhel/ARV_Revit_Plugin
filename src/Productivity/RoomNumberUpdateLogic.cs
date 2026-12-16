using System;
using System.Collections.Generic;
namespace ARV.Productivity
{
    internal sealed class RoomNumberSource
    {
        internal string Number;
        internal bool Placed;
    }
    internal static class RoomNumberUpdateLogic
    {
        // Resolve only the stored identity, never the old number: renumbering can swap numbers.
        internal static string Resolve(string uid,IDictionary<string,RoomNumberSource> rooms,out string number)
        {
            number=null;
            if(string.IsNullOrWhiteSpace(uid))return "Нет сохранённой связи с помещением. Нужна ручная привязка.";
            if(!rooms.TryGetValue(uid,out RoomNumberSource room))return "Исходное помещение удалено или больше не существует в этом документе.";
            if(!room.Placed)return "Исходное помещение не размещено или не имеет площади.";
            if(string.IsNullOrWhiteSpace(room.Number))return "У исходного помещения не заполнен номер.";
            number=room.Number;return null;
        }
    }
}
