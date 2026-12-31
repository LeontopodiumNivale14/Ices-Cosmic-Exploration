using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ICE.Utilities.GatheringHelper.RouteLoader;

// Same layout as Gather & Chill's files, minus the parts that don't matter on the planets (flying, node groups, timed nodes, aetherytes)

/// <summary>
/// One file per route: which nodes it goes to, and in what order. <br></br>
/// The nodes themselves are in the planet's file, see <see cref="TerritoryNodes"/>
/// </summary>
public class GatheringRoute
{
    public uint RouteId { get; set; }
    public uint TerritoryId { get; set; }

    /// <summary>Just so the file is readable by humans</summary>
    public string ZoneName { get; set; } = string.Empty;

    /// <summary>16 = MIN, 17 = BTN</summary>
    public uint GatheringJobId { get; set; }

    /// <summary>The order the nodes get visited in. This is what's in the file, <see cref="Nodes"/> is what the plugin uses</summary>
    public List<uint> NodeIds { get; set; } = new();

    public string? Author { get; set; }
    public string? LastUpdated { get; set; }

    /// <summary>The nodes of <see cref="NodeIds"/>, in that same order. Filled in by the loader, and it's what gets saved as NodeIds</summary>
    [JsonIgnore]
    public List<NodeInfo> Nodes { get; set; } = new();
}

/// <summary>One file per planet, with every node that's on it</summary>
public class TerritoryNodes
{
    public uint TerritoryId { get; set; }

    /// <summary>Just so the file is readable by humans</summary>
    public string ZoneName { get; set; } = string.Empty;

    public List<NodeInfo> Nodes { get; set; } = new();
}

public class NodeInfo
{
    public uint NodeId { get; set; }

    /// <summary>A list to match Gather &amp; Chill. Nodes on the planets only ever have the one spot</summary>
    public List<NodeLocation> Locations { get; set; } = new();

    [JsonIgnore]
    public Vector3 Position => Locations.Count > 0 ? Locations[0].Position : Vector3.Zero;

    /// <summary>Where to stand to gather from it</summary>
    [JsonIgnore]
    public FanInfo Fan => Locations.Count > 0 ? Locations[0].Gathering_FanInfo : new();
}

public class NodeLocation
{
    public Vector3 Position { get; set; }
    public FanInfo Gathering_FanInfo { get; set; } = new();
}

public class FanInfo
{
    public float Fan_StartAngle { get; set; } = 0f;
    public float Fan_EndAngle { get; set; } = 359f;
    public float Fan_DistanceMin { get; set; } = 1f;
    public float Fan_DistanceMax { get; set; } = 3f;
    public float Fan_Height { get; set; } = 0f;
}
