using System;
using System.Collections.Generic;
namespace ARV.LayerFlag
{
    internal static class FlagFamilyContract
    {
        public const string Name="ARV_Флажок_3";
        public const string Version="1.15.0";
        public const string Marker="ARV_Версия формул";
        public const string Fonts="ARV_Шрифты меток";
        public const int MaximumLines=64;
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
    }
}
