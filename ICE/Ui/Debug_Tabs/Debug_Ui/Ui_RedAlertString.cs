using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    internal class Ui_RedAlertString
    {
        public static Dictionary<Job, string> classJobs = new();

        public static void Draw()
        {
            if (GenericHelpers.TryGetAddonMaster<SelectString>(out var selectString))
            {
                foreach (var entry in selectString.Entries)
                {
                    if (ImGui.Button($"{entry.Text}"))
                    {
                        entry.Select();
                    }
                }
            }
            else
            {
                ImGui.Text("Select string not visible");
            }
        }
    }
}
