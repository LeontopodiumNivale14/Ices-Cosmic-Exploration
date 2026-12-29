using ICE.Utility_Ex;
using Newtonsoft.Json;
using System.Collections.Generic;

namespace ICE.ConfigFiles;

public partial class Config
{
    /// <summary>One thing on the goals list. A class goal is for all of the classes in it, and those get done one at a time</summary>
    public class AgendaGoal
    {
        public GoalType Type { get; set; } = GoalType.ToolLevel;
        /// <summary>Credits and dronebits don't need one, but if there's any in here then it only uses those</summary>
        public List<uint> Jobs { get; set; } = new();
        public int Target { get; set; } = 0;
        /// <summary>Tool level only: the last level, and all of the tool xp on top of it</summary>
        public bool MaxToolXp { get; set; } = false;
        /// <summary>Planet credits, dronebits, and mission times only. 0 = not picked yet, it turns into the planet you're on (that's what the old ones went by)</summary>
        public uint Planet { get; set; } = 0;
        /// <summary>False = ICE picks out of everything</summary>
        public bool OnlyMine { get; set; } = false;
        /// <summary>Mission times only: what it turns in at. The target is how many runs it wants of every mission</summary>
        public TurninState Turnin { get; set; } = TurninState.Gold;
        /// <summary>Mission times only: skips B rank and lower</summary>
        public bool OnlyARanks { get; set; } = true;
        public AgendaGoal Clone() => JsonConvert.DeserializeObject<AgendaGoal>(JsonConvert.SerializeObject(this))!;
    }

    public List<AgendaGoal> Agenda_Goals { get; set; } = new();
    public bool Agenda_CutIn { get; set; } = false; // Weather/timed/red alerts for a lower goal can go first
    public bool Agenda_Converted { get; set; } = false;

    #region Before it was goals

    // Nothing uses these anymore, they're only here so old configs + shared agendas can still be read
    public class AgendaInfo
    {
        public PlaylistOptions SelectedOption { get; set; } = PlaylistOptions.None;
        private ModeSelect selectedMode = ModeSelect.Standard;
        public ModeSelect SelectedMode { get => selectedMode; set => selectedMode = value.OrStandard(); }
        public uint SelectedJob { get; set; } = 8;
        public int SelectedRelicLevel { get; set; } = 17;
        public int CreditAmount { get; set; } = 30_000;
        public int PlanetAmount { get; set; } = 10_000;
        public int DronebitAmount { get; set; } = 5_000;
        public int ClassLevel { get; set; } = 100;
        public int ClassScore { get; set; } = 500_000;
    }

    public List<AgendaInfo> Cosmic_Agenda { get; set; } = new();

    #endregion

    public class AgendaProfileInfo
    {
        public string Name { get; set; } = "New Profile";
        public string Description { get; set; } = "";
        public List<AgendaInfo> MissionList { get; set; } = new(); // The old format
        public List<AgendaGoal> Goals { get; set; } = new();
    }

    public List<AgendaProfileInfo> Agenda_Profiles { get; set; } = new();
}
