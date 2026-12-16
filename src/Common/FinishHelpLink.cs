using System;
namespace ARV.Common
{
    internal static class FinishHelpLink
    {
        internal const string Url="https://buildin.ai/share/7412f7af-3fb7-4075-af58-ba54c9db636c?code=FDRA7Z";
        internal static bool ForTitle(string title)
        {return title!=null&&(title.IndexOf("отдел",StringComparison.OrdinalIgnoreCase)>=0||title.IndexOf("плинтус",StringComparison.OrdinalIgnoreCase)>=0||title.Contains("ВО_")||title.Contains("Растянуть помещения")||title.Contains("Обновить № помещений")||title.Contains("Раскрасить по параметрам"));}
        internal static bool ForCommand(string command)
        {return command=="WallStartSchedule.Command"||command=="FinishingSchedulePlugin.Command"||command=="ARV.Productivity.FloorScheduleCommand"||command=="ARV.Productivity.PlinthCommand"||command=="ARV.Productivity.RoomHeightCommand"||command=="ARV.Productivity.ColorParametersCommand"||command=="ARV.Productivity.UpdateRoomNumbersCommand"||command.StartsWith("ARV.Productivity.",StringComparison.Ordinal)&&command.Contains("Finish");}
    }
}
