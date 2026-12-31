using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper.FanGenerator;
using System.Collections.Generic;

namespace ICE.ConfigFiles;

public partial class Config
{
    public bool FailsafeRecipeSelect { get; set; } = false;
    public bool UseDummyXp { get; set; } = false;
    public Dictionary<int, CosmicHelper.XPType> DummyXP { get; set; } = new()
    {
        { 1, new CosmicHelper.XPType { CurrentXP = 0, NeededXP = 100} },
        { 2, new CosmicHelper.XPType { CurrentXP = 50, NeededXP = 200} },
        { 3, new CosmicHelper.XPType { CurrentXP = 100, NeededXP = 300} },
        { 4, new CosmicHelper.XPType { CurrentXP = 150, NeededXP = 400} },
        { 5, new CosmicHelper.XPType { CurrentXP = 200, NeededXP = 500} },
    };
    public Vector4 Picto_GatherFan { get; set; } = new(1, 1, 1, 1);
    public Vector4 Picto_SelectedFan { get; set; } = new(1, 1, 1, 1);
    public uint PictoColor_Circle { get; set; } = 2616716297;
    public uint PictoColor_Dot { get; set; } = 2616716297;
    public uint PictoColor_Cone { get; set; } = 0;
    public bool UseDummyRanks { get; set; } = false;
    public bool ShowDummyA { get; set; } = false;
    public bool ShowDummyB { get; set; } = false;
    public bool ShowDummyC { get; set; } = false;
    public bool ShowDummyD { get; set; } = false;

    public bool DisablePathfindingToRedAlert { get; set; } = false;
    public bool ShowDebugGatherInfo { get; set; } = false;
    public string AuthorName { get; set; } = "Puni.sh Community";
    public string CustomRoutePath { get; set; } = string.Empty;
    /// <summary>Resources/FishingPresets.json in the repo, the preset editor saves to it</summary>
    public string FishingPresetPath { get; set; } = string.Empty;
    public bool DisableHudClipping { get; set; } = false;

    /// <summary>Which stretch of ground the fan generator goes for when there are several</summary>
    public FanSide FanGen_Side { get; set; } = FanSide.Widest;
    /// <summary>Widest a fan can be (degrees) when going for the side closest to the player</summary>
    public int FanGen_ClosestMaxArc { get; set; } = 120;
    /// <summary>Generated fans never go above the node's height</summary>
    public bool FanGen_StayLevel { get; set; } = true;
    /// <summary>How far generated fans stay from walls, 0 = off</summary>
    public float FanGen_WallBuffer { get; set; } = 1f;
    /// <summary>How far past the edge of the walkable ground a spot can still be, the mesh stops a bit before trees and rocks</summary>
    public float FanGen_GridReach { get; set; } = 0.4f;
    /// <summary>Only use spots MappingTheRealm finds a path to</summary>
    public bool FanGen_CheckReach { get; set; } = true;

    /// <summary>What the debug window was on last, "Page/Tab"</summary>
    public string DebugPage { get; set; } = string.Empty;
    /// <summary>Game Windows in the debug window goes to whichever one you open in game</summary>
    public bool DebugFollowWindows { get; set; } = true;

    public bool HighlightVisibleMissions { get; set; } = false;
}
