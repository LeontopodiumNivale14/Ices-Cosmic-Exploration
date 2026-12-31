using System.Collections.Generic;

namespace ICE.Utilities.GatheringHelper.FanGenerator;

/// <summary>
/// Ground around a node, split into areas you can walk around in without leaving them.<br></br>
/// The inside of a rock is its own area when the mesh has a gap at the rock's edge, so it can be left out as a whole instead of spot by spot.
/// </summary>
public sealed class WalkableArea
{
    // Only areas this close matter, fans don't go past 4
    private const float NearNode = 5f;
    // Between neighbouring cells, so walking off a ledge or up a wall ends an area
    private const float MaxStep = 0.4f;
    // Closer than this it's the same floor, found from two heights
    private const float SameFloor = 0.05f;
    private const int SamplesPerArea = 250;

    private readonly Vector2 origin;
    private readonly int size;
    private readonly float cell;
    private readonly float edgeReach;
    // One grid after the other, each size * size long
    private readonly int layerSize;
    private readonly float[] heights;
    private readonly int[] areas;
    private readonly HashSet<int> outside = [];

    /// <summary>What areas there were and what happened to them, for the log</summary>
    public string Summary { get; private set; } = "no ground";

    /// <param name="layers">Heights of the same cells, looked up from different heights so floors above each other all get in</param>
    /// <param name="edgeReach">How far sideways the nearest ground can be, the mesh stops a bit before anything solid</param>
    public WalkableArea(Vector2 origin, int size, float cell, IReadOnlyList<float[]> layers, Vector3 nodePos, float edgeReach, FanFinder.ClearCheck clear)
    {
        (this.origin, this.size, this.cell, this.edgeReach) = (origin, size, cell, edgeReach);
        layerSize = size * size;
        heights = Merge(layers);
        areas = Split();
        KeepOutside(nodePos, clear);
    }

    /// <summary>
    /// Highest ground at or under this point, from the nearest cell that has any. Null if there's none within reach that we'd want to stand on.
    /// </summary>
    public Vector3? Floor(Vector3 point, float range)
    {
        var flat = new Vector2(point.X, point.Z);
        int x = (int)MathF.Floor((point.X - origin.X) / cell);
        int z = (int)MathF.Floor((point.Z - origin.Y) / cell);
        if (HighestUnder(x, z, point) is { } straightDown)
            return new Vector3(point.X, straightDown, point.Z);

        int around = (int)MathF.Ceiling(edgeReach / cell);
        float nearest = edgeReach;
        float? found = null;
        for (int dz = -around; dz <= around; dz++)
        {
            for (int dx = -around; dx <= around; dx++)
            {
                // To the cell's edge, not its middle
                var low = origin + new Vector2(x + dx, z + dz) * cell;
                float distance = Vector2.Distance(flat, Vector2.Clamp(flat, low, low + new Vector2(cell)));
                if (distance > nearest || HighestUnder(x + dx, z + dz, point) is not { } height)
                    continue;
                nearest = distance;
                found = height;
            }
        }
        // The spot that was asked for, not the cell's, so the collision checks look at where we'd really stand
        return found is { } y ? new Vector3(point.X, y, point.Z) : null;
    }

    private float? HighestUnder(int x, int z, Vector3 point)
    {
        if (x < 0 || z < 0 || x >= size || z >= size)
            return null;

        float? highest = null;
        for (int index = z * size + x; index < heights.Length; index += layerSize)
        {
            if (!outside.Contains(areas[index]))
                continue;

            float height = HeightAt(index, x, z, point);
            if (height <= point.Y + 0.05f && !(height <= highest))
                highest = height;
        }
        return highest;
    }

    // Follows the slope inside the cell. With one height for the whole cell a slope turns into stairs, and those look steeper than it is.
    private float HeightAt(int index, int x, int z, Vector3 point)
    {
        var offset = Vector2.Clamp(new Vector2(point.X, point.Z) - Middle(index), new Vector2(-cell / 2f), new Vector2(cell / 2f)) / cell;
        return heights[index] + Slope(index, x, z, 1, 0) * offset.X + Slope(index, x, z, 0, 1) * offset.Y;
    }

    // Height change per cell in one direction, from whichever neighbours are part of the same ground
    private float Slope(int index, int x, int z, int dx, int dz)
    {
        float height = heights[index];
        return (Neighbour(x - dx, z - dz, height), Neighbour(x + dx, z + dz, height)) switch
        {
            ({ } before, { } after) => (after - before) / 2f,
            ({ } before, null) => height - before,
            (null, { } after) => after - height,
            _ => 0f,
        };
    }

    private float? Neighbour(int x, int z, float height)
    {
        if (x < 0 || z < 0 || x >= size || z >= size)
            return null;

        float? closest = null;
        for (int index = z * size + x; index < heights.Length; index += layerSize)
        {
            float gap = MathF.Abs(heights[index] - height);
            if (gap <= MaxStep && !(gap >= MathF.Abs((closest ?? float.PositiveInfinity) - height)))
                closest = heights[index];
        }
        return closest;
    }

    private float[] Merge(IReadOnlyList<float[]> layers)
    {
        var merged = layers.SelectMany(layer => layer).ToArray();
        for (int index = layerSize; index < merged.Length; index++)
        {
            for (int above = index - layerSize; above >= 0; above -= layerSize)
            {
                if (MathF.Abs(merged[above] - merged[index]) < SameFloor)
                    merged[index] = float.NaN;
            }
        }
        return merged;
    }

    // Numbers every connected patch of cells, -1 where there's no ground
    private int[] Split()
    {
        var result = new int[heights.Length];
        Array.Fill(result, -1);
        int next = 0;
        var open = new Queue<int>();
        for (int start = 0; start < heights.Length; start++)
        {
            if (result[start] >= 0 || float.IsNaN(heights[start]))
                continue;

            result[start] = next;
            open.Enqueue(start);
            while (open.TryDequeue(out int index))
            {
                int spot = index % layerSize;
                int x = spot % size, z = spot / size;
                for (int layer = 0; layer < heights.Length; layer += layerSize)
                {
                    if (x > 0) Visit(index, layer + spot - 1);
                    if (x < size - 1) Visit(index, layer + spot + 1);
                    if (z > 0) Visit(index, layer + spot - size);
                    if (z < size - 1) Visit(index, layer + spot + size);
                }
            }
            next++;
        }
        return result;

        void Visit(int from, int to)
        {
            if (result[to] >= 0 || float.IsNaN(heights[to]) || MathF.Abs(heights[to] - heights[from]) > MaxStep)
                return;
            result[to] = result[from];
            open.Enqueue(to);
        }
    }

    private void KeepOutside(Vector3 nodePos, FanFinder.ClearCheck clear)
    {
        var node = new Vector2(nodePos.X, nodePos.Z);
        var nearby = Enumerable.Range(0, areas.Length)
            .Where(i => areas[i] >= 0 && Vector2.Distance(Middle(i), node) <= NearNode)
            .GroupBy(i => areas[i])
            .Select(g => (Area: g.Key, Cells: g.ToList()))
            .OrderByDescending(a => a.Cells.Count)
            .ToList();
        if (nearby.Count == 0)
            return;

        var samples = nearby.Select(a =>
        {
            int count = Math.Min(SamplesPerArea, a.Cells.Count);
            return Enumerable.Range(0, count).Select(i => Spot(a.Cells[(int)((long)i * a.Cells.Count / count)])).ToList();
        }).ToList();

        var all = samples.SelectMany(s => s).ToList();
        bool oneSided = FanFinder.CollisionIsOneSided(all, clear);
        var cover = FanFinder.FindCover(all, clear);

        var shares = new List<(float Inside, float Roof)>();
        int offset = 0;
        foreach (var spots in samples)
        {
            var mine = cover.Skip(offset).Take(spots.Count).ToList();
            offset += spots.Count;
            shares.Add((mine.Count(c => c == FanFinder.Cover.Inside) / (float)mine.Count, mine.Count(c => c == FanFinder.Cover.Roof) / (float)mine.Count));
        }

        // When lines stop from both sides, a rock's inside just looks covered. Then it only counts as one if there's also ground in the open
        bool anyInTheOpen = shares.Any(s => s.Roof + s.Inside < 0.2f);
        var parts = new List<string>();
        for (int i = 0; i < nearby.Count; i++)
        {
            var (inside, roof) = shares[i];
            // Partly inside means the rock's ground runs into the ground around it, dropping that would lose the good part too
            bool drop = inside > 0.8f || (!oneSided && anyInTheOpen && inside + roof > 0.8f);
            if (!drop)
                outside.Add(nearby[i].Area);
            if (nearby[i].Cells.Count * cell * cell >= 1f)
                parts.Add($"{nearby[i].Cells.Count * cell * cell:0.0} sq yalms {(drop ? "dropped" : "kept")} ({inside:P0} inside something, {roof:P0} under something)");
        }
        Summary = $"{nearby.Count} areas, big ones: {string.Join(", ", parts)}. Collision is {(oneSided ? "one" : "two")}-sided. Heights from the node at 1.5y: {DescribeRing(nodePos)}";
    }

    // Every floor there is, so the log can tell "no mesh there" from "ground too high or low"
    private string DescribeRing(Vector3 nodePos) => string.Join(", ", Enumerable.Range(0, 12).Select(i =>
    {
        var point = FanFinder.PointOnFan(nodePos, i * 30, 1.5f);
        int x = (int)MathF.Floor((point.X - origin.X) / cell), z = (int)MathF.Floor((point.Z - origin.Y) / cell);
        var floors = Enumerable.Range(0, heights.Length / layerSize)
            .Select(layer => heights[layer * layerSize + z * size + x])
            .Where(h => !float.IsNaN(h)).Order().Select(h => $"{h - nodePos.Y:0.0}").ToList();
        return $"{i * 30}°={(floors.Count > 0 ? string.Join("/", floors) : "none")}";
    }));

    private Vector2 Middle(int index) => origin + new Vector2(index % layerSize % size + 0.5f, index % layerSize / size + 0.5f) * cell;

    private Vector3 Spot(int index)
    {
        var middle = Middle(index);
        return new(middle.X, heights[index], middle.Y);
    }
}
