using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using ChillCore.Reflection;
using FFXIVClientStructs;
using ICE.Ui.MainUi.HelpFolder;
using ICE.Ui.MainUi.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ICE.Ui
{
    internal class InfoWindow : ThemedWindow
    {
        public InfoWindow() : base($"Ice's Cosmic Exploration - Info")
        {
            Flags = ImGuiWindowFlags.None;
            SizeConstraints = new()
            {
                MinimumSize = new Vector2(300, 300),
                MaximumSize = new Vector2(4000, 4000),
            };

            P.windowSystem.AddWindow(this);
            AllowPinning = true;
            AllowClickthrough = true;
        }

        public void Dispose()
        {
            P.windowSystem.RemoveWindow(this);
        }

        public override void Draw()
        {
            ImGui.Text("Hi! Welcome to Ice's Cosmic Exploration [Short form, I.C.E.]");
            ImGui.Bullet();
            ImGui.TextWrapped("This plugin is meant to help you with your cosmic exploration needs, " +
                              "from automating the gathering and crafting process, to the buying of shop items or spending those planetary credits away.");

            helpSelect_Required.Draw();
        }
    }
}
