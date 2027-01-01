using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;

namespace ICE.Ui
{
    /// <summary>What it's doing, why, and when the next weather/timed one is. Remembers if you had it open or not</summary>
    internal class StatusWindow : ThemedWindow
    {
        private const float TextWidth = 320f;

        public StatusWindow() : base("ICE Status")
        {
            // The width is always the same, so it only gets taller when there's more to say
            Flags = ImGuiWindowFlags.AlwaysAutoResize;
            RespectCloseHotkey = false;
            IsOpen = C.ShowStatusWindow;

            P.windowSystem.AddWindow(this);
            AllowPinning = true;
            AllowClickthrough = true;
        }

        public void Dispose()
        {
            P.windowSystem.RemoveWindow(this);
        }

        public void Show(bool show)
        {
            IsOpen = show;
            C.ShowStatusWindow = show;
            C.SaveDebounced();
        }

        // The X on the window
        public override void OnClose()
        {
            if (C.ShowStatusWindow)
                Show(false);
        }

        // It can stop because you left the planet, so in that case it stays to say that
        public override bool DrawConditions()
            => PlayerHelper.IsInCosmicZone() || SchedulerMain.State != IceState.Idle || RunStatus.Current.Why != string.Empty;

        public override void Draw()
        {
            var status = RunStatus.Current;
            var idle = SchedulerMain.State == IceState.Idle;
            var dim = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
            var color = idle ? (status.Why == string.Empty ? dim : MissionUi.Orange)
                : SchedulerMain.State == IceState.Waiting ? MissionUi.Orange : MissionUi.Green;

            var width = TextWidth * ImGuiHelpers.GlobalScale;
            using var wrap = ImRaii.TextWrapPos(ImGui.GetCursorPosX() + width);

            Line(status.Text, color);
            Line(status.Why, dim);
            if (status.Next is { } upcoming)
            {
                var left = upcoming.At - DateTime.UtcNow;
                Line($"Next weather/timed one: \"{upcoming.Name}\" on {upcoming.Planet} {(left > TimeSpan.Zero ? $"in {MissionUi.FormatTime(left)}" : "any moment now")}", null);
            }

            // Keeps the width the same for short text
            ImGui.Dummy(new Vector2(width, 0));
        }

        private static void Line(string text, Vector4? color)
        {
            if (text == string.Empty)
                return;

            using var push = ImRaii.PushColor(ImGuiCol.Text, color ?? Vector4.One, color != null);
            ImGui.TextUnformatted(text);
        }
    }
}
