using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using ICE.Utilities.GatheringHelper;
using ICE.Utility_Ex;
using System.IO;
using System.Text;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    /// <summary>Editor for Resources/FishingPresets.json, the file that everyone's presets get updated from</summary>
    internal class Ui_FishPresets
    {
        private static readonly FileDialogManager fileDialog = new();

        private static string search = string.Empty;
        private static bool onlyMissing = false;
        private static bool onlyChanged = false;
        private static uint selectedMission = 0;
        private static string message = string.Empty;

        public static void Draw()
        {
            DrawFileButtons();
            ImGui.Separator();

            if (ImGui.BeginTable("Fish Editor | Window Selector", 2, ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit, ImGui.GetContentRegionAvail()))
            {
                ImGui.TableSetupColumn("Mission Selector", ImGuiTableColumnFlags.WidthFixed, 320 * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Mission Details", ImGuiTableColumnFlags.WidthStretch);

                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.SetNextItemWidth(-1);
                ImGui.InputTextWithHint("##Search", "Search name or ID", ref search, 100);
                ImGui.Checkbox("Missing", ref onlyMissing);
                ImGui.SameLine();
                ImGui.Checkbox("Changed", ref onlyChanged);
                using (var missionSelection = ImRaii.Child("Mission Selection Child", ImGui.GetContentRegionAvail()))
                {
                    if (missionSelection.Success)
                        MissionSelector();
                }

                ImGui.TableNextColumn();
                using (var missionDetails = ImRaii.Child("Mission Selection Info", ImGui.GetContentRegionAvail()))
                {
                    if (missionDetails.Success)
                        Mission_DetailedView();
                }

                ImGui.EndTable();
            }

            fileDialog.Draw();
        }

        // ── The file ─────────────────────────────────────────────────────────

        private static void DrawFileButtons()
        {
            var path = C.FishingPresetPath;
            using (ImRaii.Disabled(!FishingPresets.HasChanges))
            {
                if (ImGui.Button(FishingPresets.HasChanges ? $"Save ({FishingPresets.Changed.Count})###SavePresets" : "Save###SavePresets"))
                {
                    if (path == string.Empty)
                        PickFile();
                    else
                        Save(path);
                }
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(path == string.Empty
                    ? "Asks where FishingPresets.json is the first time (ICE/Resources in the repo)"
                    : $"Saves to {path}\n\nPeople get it once that file is pushed to the main branch");

            ImGui.SameLine();
            using (ImRaii.Disabled(!FishingPresets.HasChanges || !ImGui.IsKeyDown(ImGuiKey.LeftShift)))
            {
                if (ImGui.Button("Undo all changes"))
                    Try(() => FishingPresets.Discard(path), "Back to what's in the file");
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold Shift. Drops everything that you haven't saved");

            ImGui.SameLine();
            if (ImGui.Button("Pick file"))
                PickFile();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(path == string.Empty ? "Not picked yet" : path);

            ImGui.SameLine();
            if (ImGui.Button("Copy whole file"))
            {
                ImGui.SetClipboardText(FishingPresets.Export(DateTime.UtcNow));
                message = "Copied, it can replace everything in the file on GitHub";
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("To paste over the one on GitHub, if you don't want to go through the repo on your PC");

            ImGui.SameLine();
            if (ImGui.Button("Edit on GitHub"))
                Util.OpenLink(FishingPresets.EditUrl);

            ImGui.SameLine();
            using (ImRaii.Disabled(FishingPresets.IsChecking || FishingPresets.HasChanges))
            {
                if (ImGui.Button("Update now"))
                    FishingPresets.CheckNow();
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Gets the ones that are on GitHub.\nIt can take around 5 minutes for something you just pushed to show up there");

            ImGui.TextDisabled(FishingPresets.IsChecking ? "Checking..." : FishingPresets.Status);
            if (message != string.Empty)
            {
                ImGui.SameLine();
                ImGui.TextUnformatted($"·  {message}");
            }
        }

        private static void PickFile()
        {
            fileDialog.SaveFileDialog("Where FishingPresets.json is (ICE/Resources in the repo)", ".json", "FishingPresets", ".json", (success, path) =>
            {
                if (!success || string.IsNullOrEmpty(path))
                    return;

                C.FishingPresetPath = path;
                C.Save();
                if (FishingPresets.HasChanges)
                    Save(path);
            }, C.FishingPresetPath == string.Empty ? null : Path.GetDirectoryName(C.FishingPresetPath));
        }

        private static void Save(string path) => Try(() => FishingPresets.SaveTo(path), $"Saved at {DateTime.Now:HH:mm}");

        private static void Try(Action action, string done)
        {
            try
            {
                action();
                message = done;
            }
            catch (Exception ex)
            {
                message = $"That didn't work: {ex.Message}";
                IceLogging.Error($"Fishing preset editor: {ex}");
            }
        }

        // ── The missions ─────────────────────────────────────────────────────

        private static void MissionSelector()
        {
            var term = search.Trim();
            foreach (var moon in MoonRegistery.All)
            {
                var list = CosmicInfo.Missions
                    .Where(x => x.Value.IsFishMission && x.Value.MapInfo.TerritoryId == moon.TerritoryId)
                    .Where(x => term == string.Empty || x.Key.ToString().Contains(term) || x.Value.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
                    .Where(x => !onlyMissing || !FishingPresets.Has(x.Key))
                    .Where(x => !onlyChanged || FishingPresets.Changed.Contains(x.Key))
                    .ToList();
                if (list.Count == 0)
                    continue;

                DebugWindow.Header(moon.DisplayName);
                foreach (var (missionId, mission) in list)
                {
                    if (!FishingPresets.Has(missionId))
                    {
                        IceGui.Icon(FontAwesomeIcon.ExclamationTriangle);
                        ImGui.SameLine();
                    }

                    var changed = FishingPresets.Changed.Contains(missionId) ? "*" : "";
                    if (ImGui.Selectable($"[{missionId}] - {mission.Name}{changed}###{missionId}", missionId == selectedMission))
                        selectedMission = missionId;
                }
            }
        }

        private static void Mission_DetailedView()
        {
            if (!CosmicInfo.Missions.TryGetValue(selectedMission, out var missionInfo))
            {
                ImGui.TextDisabled("Pick a mission on the left");
                return;
            }

            ImGui.AlignTextToFramePadding();
            ImGui.Text($"[{selectedMission}] {missionInfo.Name}");
            ImGui.SameLine();
            if (ImGui.Button("Copy Mission Name"))
                ImGui.SetClipboardText($"[{selectedMission}] {missionInfo.Name}");

            if (ImGui.Button("Paste preset"))
                PastePreset();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Uses the autohook preset (or folder) that's on your clipboard for this mission, instead of the one it has");

            if (!FishingPresets.All.TryGetValue(selectedMission, out var preset))
            {
                ImGui.TextDisabled("There's no preset for this one yet");
                return;
            }

            ImGui.SameLine();
            using (ImRaii.Disabled(!P.AutoHook.Installed))
            {
                if (ImGui.Button("Try it in AutoHook"))
                {
                    P.AutoHook.DeleteAllAnonymousPresets();
                    if (preset.StartsWith("AHFOLDER"))
                        P.AutoHook.CreateAndSelectAnonymousFolder(preset);
                    else
                        P.AutoHook.CreateAndSelectAnonymousPreset(preset);
                }
            }

            ImGui.SameLine();
            if (ImGui.Button("Copy preset"))
                ImGui.SetClipboardText(preset);

            ImGui.SameLine();
            if (ImGui.Button("Copy for wiki"))
                ImGui.SetClipboardText(ExportWiki(missionInfo.Name, preset));

            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.IsKeyDown(ImGuiKey.LeftShift)))
            {
                if (ImGui.Button("Remove"))
                    FishingPresets.Set(selectedMission, null);
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold Shift");

            ImGui.TextDisabled($"{(preset.StartsWith("AHFOLDER") ? "Folder" : "Preset")}, {preset.Length:N0} characters");
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextUnformatted(preset.Length > 200 ? preset[..200] + "..." : preset);
        }

        private static void PastePreset()
        {
            var clipboard = (ImGui.GetClipboardText() ?? string.Empty).Trim();
            if (!FishingPresets.IsValid(clipboard, out var problem))
            {
                message = $"Can't use what's on your clipboard, {problem}";
                return;
            }

            FishingPresets.Set(selectedMission, clipboard);
            message = $"[{selectedMission}] changed, not saved yet";
        }

        private static string ExportWiki(string name, string preset)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"### [{selectedMission}] {name}");
            sb.AppendLine("```");
            sb.AppendLine(preset);
            sb.AppendLine("```");
            return sb.ToString();
        }
    }
}
