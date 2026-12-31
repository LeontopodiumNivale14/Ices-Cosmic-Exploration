using System.Collections.Generic;

namespace ICE.ConfigFiles;

public partial class Config
{
    public bool Cosmodrone_Buy { get; set; } = true;
    public int Cosmodrone_BuyAt { get; set; } = 4000;
    public int Cosmodrone_MaxKeep { get; set; } = 0;
    public bool Cosmodrone_Run { get; set; } = false;

    /// <summary>By planet (territory id), since each one has its own boxes</summary>
    public Dictionary<uint, DroneBoxStats> Cosmodrone_Stats { get; set; } = new();

    public class DroneBoxStats
    {
        /// <summary>First thing that got counted after the last reset, in UTC</summary>
        public DateTime Since { get; set; }
        public int Bought { get; set; } = 0;
        public int Opened { get; set; } = 0;
        /// <summary>Artifacts that we picked up. Can be more than what you've opened, since there could already be one out there</summary>
        public int Looted { get; set; } = 0;
        /// <summary>Item id -> how many</summary>
        public Dictionary<uint, int> Loot { get; set; } = new();
    }
}
