using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ICE.Utilities.GatheringHelper.RouteLoader;

/// <summary>
/// How route files used to look, with the nodes inside of the route itself. <br></br>
/// Only here so the ones people have saved on their pc still load
/// </summary>
internal class OldRouteFile
{
    [JsonPropertyName("route_id")]
    public uint RouteId { get; set; }

    [JsonPropertyName("territory_id")]
    public uint TerritoryId { get; set; }

    [JsonPropertyName("gathering_job_id")]
    public uint GatheringJobId { get; set; }

    [JsonPropertyName("author")]
    public string? Author { get; set; }

    [JsonPropertyName("date_modified")]
    public string? DateModified { get; set; }

    [JsonPropertyName("node")]
    public List<OldNode>? Nodes { get; set; }

    public class OldNode
    {
        [JsonPropertyName("node_id")]
        public uint NodeId { get; set; }

        [JsonPropertyName("position")]
        public Vector3 Position { get; set; }

        [JsonPropertyName("radius_start")]
        public float RadiusStart { get; set; } = 0f;

        [JsonPropertyName("radius_end")]
        public float RadiusEnd { get; set; } = 359f;

        [JsonPropertyName("min_distance")]
        public float MinDistance { get; set; } = 1f;

        [JsonPropertyName("max_distance")]
        public float MaxDistance { get; set; } = 3f;

        [JsonPropertyName("fan_height")]
        public float FanHeight { get; set; } = 0f;
    }

    public GatheringRoute ToRoute() => new()
    {
        RouteId = RouteId,
        TerritoryId = TerritoryId,
        GatheringJobId = GatheringJobId,
        NodeIds = Nodes?.Select(x => x.NodeId).ToList() ?? [],
        Author = Author,
        LastUpdated = DateModified,
    };

    public TerritoryNodes ToNodes() => new()
    {
        TerritoryId = TerritoryId,
        Nodes = Nodes?.Select(x => new NodeInfo
        {
            NodeId = x.NodeId,
            Locations =
            [
                new()
                {
                    Position = x.Position,
                    Gathering_FanInfo = new()
                    {
                        Fan_StartAngle = x.RadiusStart,
                        Fan_EndAngle = x.RadiusEnd,
                        Fan_DistanceMin = x.MinDistance,
                        Fan_DistanceMax = x.MaxDistance,
                        Fan_Height = x.FanHeight,
                    }
                }
            ]
        }).ToList() ?? [],
    };
}
