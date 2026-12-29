using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Enums
{
    [Flags]
    public enum ModeSelect
    {
        Standard = 0,
        RelicMode = 1,
        LevelMode = 2,
        // ScoreMode = 3,
        // MissionGoldMode = 4, (removed, don't use 3 or 4 for something else since they can still be in someone's config)

        AgendaMode = 10,
    }

    public static class ModeSelectEx
    {
        /// <summary>Configs + shared agendas can still have a mode saved that doesn't exist anymore, those turn into Standard</summary>
        public static ModeSelect OrStandard(this ModeSelect mode) => Enum.IsDefined(mode) ? mode : ModeSelect.Standard;
    }
}
