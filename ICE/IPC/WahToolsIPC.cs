using ChillCore.IPC;

namespace ICE.IPC
{
    /// <summary>
    /// Calls for the fishing part of WahTools (it calls that part Feesh). The mission ones are in 20.0.0.132, older ones might not have them. <br></br>
    /// What ICE does with these is all in <see cref="WahToolsHandler"/>
    /// </summary>
    public class WahToolsIPC
    {
        public const string Name = "WahTools";
        public const string Repo = "https://puni.sh/api/repository/wah";

        public WahToolsIPC() => IceIPC.Init(this, "WahTools.Feesh", SafeWrapper.AnyException);

        /// <summary>Fishes the mission that you're on, up to this score. 0 = it goes for gold. False if it can't right now</summary>
        [IceIPC] public readonly Func<int, bool> StartMission = null!;
        /// <summary>False if it wasn't fishing one. It still needs a moment to put the rod away after this</summary>
        [IceIPC] public readonly Func<bool> StopMission = null!;
        /// <summary>What it's doing, or why it stopped. Just text for the user</summary>
        [IceIPC] public readonly Func<string?> MissionStatus = null!;
        /// <summary>If any part of WahTools is doing something, so not only the fishing</summary>
        [IceIPC("WahTools.IsBusy", applyPrefix: false)] public readonly Func<bool> IsBusy = null!;

        // The mission it was fishing, and if it got to the score that we wanted
        [IceIPCEvent] public void MissionDone(uint missionId, bool goalMet) => WahToolsHandler.Finished(missionId, goalMet);

        /// <summary>In the plugin list at all, so this counts if it's turned off too</summary>
        public bool Installed => PluginList.Installed(Name);
        /// <summary>Installed + turned on</summary>
        public bool Enabled => PluginList.Enabled(Name);

        /// <summary>It's on, and it's a version that can fish missions for us. The older ones don't have this call, so there's nothing that answers</summary>
        public bool Ready => Enabled && MissionStatus() != null;
    }
}
