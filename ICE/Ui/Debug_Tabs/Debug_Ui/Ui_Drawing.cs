using Dalamud.Interface.Utility.Raii;
using ICE.Scheduler.Handlers.PictoStuff;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.ImGuiTools;
using System.Collections.Generic;
using System.Text;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    /// <summary>For looking at how something gets drawn</summary>
    internal class Ui_Drawing
    {
        #region Shapes & Bars

        private static int currentXp = 0;
        private static int neededXp = 100;
        private static int maxXp = 200;

        private static Vector3 worldPos = Vector3.Zero;
        private static float scale = 1.0f;
        private static float height = 1.0f;

        public static void Draw()
        {
            DebugWindow.Header("XP bar");
            ImGui.SetNextItemWidth(200);
            ImGui.InputInt("Current XP", ref currentXp);
            ImGui.SetNextItemWidth(200);
            ImGui.InputInt("Needed XP", ref neededXp);
            ImGui.SetNextItemWidth(200);
            ImGui.InputInt("Max XP", ref maxXp);
            ImGui_Ice.Draw_XPBar(currentXp, neededXp, maxXp, size: new Vector2(200, 10));

            DebugWindow.Header("Icon in the world");
            if (ImGui.Button($"Set Location: {worldPos:N2}##SetPositionForDraw"))
                worldPos = Player.Position;
            ImGui.SetNextItemWidth(200);
            ImGui.DragFloat("Height", ref height, 0.1f, 0, 10);
            ImGui.SetNextItemWidth(200);
            ImGui.DragFloat("Scale", ref scale, 0.1f, 0.1f, 20);
            if (worldPos != Vector3.Zero && CosmicHelper.ClassInfoDict[8].JobIcon.GetWrapOrDefault() is { } icon)
            {
                // PictoManager.DrawIcon(icon.Handle, new(worldPos.X, worldPos.Y + height, worldPos.Z), new(24 * scale));
                ImGui.Image(icon.Handle, new Vector2(24 * scale));
            }
            Ui_WorldIconTEst.DrawControls();
            Ui_WorldIconTEst.DrawOverlay();

            DebugWindow.Header("Messages");
            if (ImGui.Button("Test Toast"))
            {
                string message = "[I.C.E.] You didn't read the little warning in the mission setup\n" +
                    "You need to update autohook for you to be able to fish here on Auxesia. Please swap to testing version";
                Svc.Chat.Print(new()
                {
                    Type = Dalamud.Game.Text.XivChatType.ErrorMessage,
                    Message = message,
                });
                Svc.Toasts.ShowNormal(message);
            }

            DebugWindow.Header("Picto");
            if (ImGui.CollapsingHeader("Test Picto"))
                PictoManager.DrawPicto();
        }

        #endregion

        #region Game font icons

        private const int FirstIcon = 0xE000;
        private const int LastIcon = 0xE0FF;

        // The ones that actually have something to show
        private static readonly (int First, int Last)[] KnownIcons =
        [
            (0xE020, 0xE02B),
            (0xE031, 0xE035),
            (0xE037, 0xE044),
            (0xE048, 0xE04E),
            (0xE050, 0xE08A),
            (0xE08F, 0xE0C6),
            (0xE0D0, 0xE0DB),
            (0xE0E0, 0xE0E9),
        ];

        private static bool onlyKnown = true;
        // Icon + the name you gave it (that part is optional)
        private static readonly SortedDictionary<int, string> picked = new();

        public static void DrawFont()
        {
            ImGui.TextDisabled("Click on one to copy its code. Tick the ones that you want in the dictionary, the name is optional");
            ImGui.Checkbox("Only the ones with an icon", ref onlyKnown);

            using (ImRaii.Disabled(picked.Count == 0))
            {
                ImGui.SameLine();
                if (ImGui.Button($"Copy {picked.Count} as a dictionary"))
                    ImGui.SetClipboardText(PickedAsCode());
                ImGui.SameLine();
                if (ImGui.Button("Clear"))
                    picked.Clear();
            }

            using var table = ImRaii.Table("Game Font Icons", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY);
            if (!table.Success)
                return;
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("##Picked");
            ImGui.TableSetupColumn("Icon");
            ImGui.TableSetupColumn("Code");
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, 200);
            ImGui.TableHeadersRow();

            for (int i = FirstIcon; i <= LastIcon; i++)
            {
                if (onlyKnown && !KnownIcons.Any(x => i >= x.First && i <= x.Last))
                    continue;

                using var id = ImRaii.PushId(i);
                var code = $"\\u{i:X4}";
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                var isPicked = picked.TryGetValue(i, out var name);
                if (ImGui.Checkbox("##Pick", ref isPicked))
                {
                    if (isPicked)
                        picked[i] = name = string.Empty;
                    else
                        picked.Remove(i);
                }

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                if (ImGui.Selectable(((char)i).ToString()))
                    ImGui.SetClipboardText(code);

                ImGui.TableNextColumn();
                if (ImGui.Selectable(code))
                    ImGui.SetClipboardText(code);

                ImGui.TableNextColumn();
                if (!isPicked)
                    continue;
                name ??= string.Empty;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.InputText("##Name", ref name, 100))
                    picked[i] = name;
            }
        }

        private static string PickedAsCode()
        {
            var sb = new StringBuilder();
            sb.AppendLine("// Generated Icon Dictionary");
            sb.AppendLine("private static readonly Dictionary<string, string> Icons = new()");
            sb.AppendLine("{");
            foreach (var (icon, name) in picked)
                sb.AppendLine($"    {{ \"{(CleanName(name) is { Length: > 0 } clean ? clean : $"u{icon:X4}")}\", \"\\u{icon:X4}\" }},");
            sb.AppendLine("};");
            return sb.ToString();
        }

        // Only what you can have in a variable name, and it can't start with a number
        private static string CleanName(string name)
        {
            var clean = string.Concat(name.Trim().Where(x => char.IsLetterOrDigit(x) || x is '_' or ' ')).Replace(' ', '_');
            return clean.Length > 0 && char.IsDigit(clean[0]) ? $"_{clean}" : clean;
        }

        #endregion
    }
}
