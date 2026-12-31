using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using ICE.Utilities.GatheringHelper.RouteLoader;
using System.Collections.Generic;

namespace ICE.Utilities.GatheringHelper.FanGenerator;

public enum FanSide
{
    /// <summary>The longest stretch of usable ground</summary>
    Widest,
    /// <summary>The stretch nearest to where the player is standing, cut down to a set width</summary>
    ClosestToPlayer,
}

/// <param name="PlayerAngle">Which way the player is from the node, see <see cref="FanFinder.AngleTo"/></param>
/// <param name="MaxArc">Widest the fan can be, in degrees. Only used by <see cref="FanSide.ClosestToPlayer"/></param>
/// <param name="StayLevel">Never use ground above the node, even if that means finding nothing</param>
/// <param name="WallBuffer">How far to stay from walls, given up on when that leaves nothing decent. 0 = off</param>
public sealed record FanOptions(FanSide Side, float PlayerAngle, int MaxArc, bool StayLevel, float WallBuffer);

/// <param name="Arc">Degrees the fan covers</param>
/// <param name="UsableAngles">Every degree that had ground, including the ones that didn't make it into the fan</param>
/// <param name="Reachable">False when it was checked and there's no confirmed way to get there</param>
/// <param name="Report">What was found in each direction, to see why a side was or wasn't picked</param>
public sealed record FanResult(FanInfo Fan, int Arc, int UsableAngles, bool Reachable = true, string Report = "");

/// <summary>
/// Turns "is there floor here?" lookups into a fan. Doesn't care which mesh is answering.<br></br>
/// Same rules as Gather &amp; Chill's, minus the parts for landing and swimming.<br></br>
/// Ground level with the node (or below it) beats raised ground, a sudden step or something in the way ends the fan,
/// and the fan can be picked by which side the player is on instead of by size.
/// </summary>
public static class FanFinder
{
    /// <summary>
    /// Highest floor at or under this point, or null. What counts as floor is up to whoever is answering.
    /// </summary>
    public delegate Vector3? FloorLookup(Vector3 point, float rangeXZ);

    /// <summary>
    /// For each line, true when nothing solid is in the way.
    /// </summary>
    public delegate bool[] ClearCheck(IReadOnlyList<(Vector3 From, Vector3 To)> lines);

    /// <summary>
    /// For each spot on the ground, true when there's a way to get to it.
    /// </summary>
    public delegate bool[] ReachCheck(IReadOnlyList<Vector3> spots);

    internal enum Cover
    {
        /// <summary>Open sky</summary>
        None,
        /// <summary>Something overhead, like a cave or an overhang</summary>
        Roof,
        /// <summary>Inside something solid. Rocks are hollow and the mesh carries on underneath them</summary>
        Inside,
    }

    private readonly record struct Ground(Vector3 Near, Vector3 Far, float Highest);

    // We have to end up within about 3.4 of the node. Standing 2 away, that leaves about 2.7 of height to play with.
    private const float MaxHeightGap = 2.7f;
    /// <summary>Same limit in a straight line, for standing further out. Slightly less because we don't stop on the exact spot</summary>
    private const float MaxGatherDistance = 3.3f;
    private const float LevelAllowance = 0.5f;
    /// <summary>Meshes aren't exact, so "not above the node" still needs a little slack</summary>
    private const float MeshSlack = 0.2f;
    private const float StepHeight = 0.5f;
    private const float GroundTolerance = 0.5f;
    private const float FloorRange = 0.2f;
    /// <summary>Slimmer than this isn't worth using if raised ground has something better</summary>
    private const int DecentArc = 30;
    /// <summary>Slimmer than this is more likely a gap in the collision than a real spot</summary>
    private const int SliverArc = 10;
    private const int Circle = 360;
    private static readonly float[] SkySteps = [1.5f, 3f, 5f, 8f, 13f, 30f];

    private static readonly float[] GatheringDistances = [1f, 1.5f, 2f];
    // Normal first. The ones further out are for nodes inside a rock or behind one, where there's nowhere to stand up close
    private static readonly float[][] GatheringBands =
    [
        GatheringDistances,
        [1.5f, 2f, 2.5f],
        [2f, 2.25f, 2.5f],
        [2.25f, 2.5f, 2.75f],
    ];
    /// <summary>An earlier band is kept as long as it has this much of the width a later one would get</summary>
    private const float KeepBandAt = 2f / 3f;

    // How good a fan's spots are, lower is better. Below these it's the number of the candidate it came from
    private const int BuriedTier = 40;
    private const int CoveredTier = 50;
    private const int NarrowTier = 100;
    private const int BlockedTier = 200;
    private const int UnreachableTier = 300;

    private const int ReachStep = 10;
    private const int MaxReachAttempts = 8;

    /// <summary>
    /// Fan to gather from. Close to the node when that's any good, further out when the node is buried in something.
    /// </summary>
    public static FanResult? FindGatheringFan(Vector3 nodePos, FanOptions options, FloorLookup floor, ClearCheck clear, ReachCheck? reach = null) =>
        BestBand(distances => FindOnGround(nodePos, distances, options, floor, clear, reach));

    // Best kind of ground first, then the earliest band that isn't much narrower than the others
    private static FanResult? BestBand(Func<float[], (FanResult Result, int Tier)?> find)
    {
        var found = new List<(FanResult Result, int Tier)>();
        foreach (var distances in GatheringBands)
        {
            if (find(distances) is not { } fan)
                continue;

            found.Add(fan);
            // Can't get any better than the whole arc on the best ground
            if (fan.Tier == 0 && fan.Result.Arc >= Circle)
                break;
        }
        if (found.Count == 0)
            return null;

        int bestTier = found.Min(f => f.Tier);
        var good = found.Where(f => f.Tier == bestTier).Select(f => f.Result).ToList();
        int widest = good.Max(r => r.Arc);
        return good.First(r => r.Arc >= widest * KeepBandAt);
    }

    // Feels out to both sides along the fan, and past its far edge. Not back towards the node, that's allowed to be close.
    private static IEnumerable<(Vector3 From, Vector3 To)> BufferLines(Vector3 near, Vector3 far, float buffer)
    {
        if (buffer <= 0)
            yield break;

        var outward = Vector3.Normalize(new Vector3(far.X - near.X, 0, far.Z - near.Z)) * buffer;
        var sideways = new Vector3(-outward.Z, 0, outward.X);
        foreach (var point in new[] { near, (near + far) / 2f, far })
        {
            yield return (point, point + sideways);
            yield return (point, point - sideways);
        }
        yield return (far, far + outward);
    }

    // Being on the same side of a wall as the node matters most. After that level beats raised, and at each height
    // room around it beats just being open. Blocked ground is only there so a cramped node still gets something.
    private static (FanResult Result, int Tier)? FindOnGround(Vector3 nodePos, float[] distances, FanOptions options, FloorLookup floor, ClearCheck clear, ReachCheck? reach)
    {
        var grounds = new List<Ground?[]>();
        var candidates = new List<float?[]>();
        foreach (var allowedAbove in options.StayLevel ? new[] { MeshSlack } : new[] { LevelAllowance, MaxHeightGap })
        {
            var ground = new Ground?[Circle];
            for (int i = 0; i < Circle; i++)
                ground[i] = FindGround(nodePos, i, distances, allowedAbove, floor);

            grounds.Add(ground);
            if (options.WallBuffer > 0)
                candidates.Add(OnlyOpen(ground, options.WallBuffer, clear));
            candidates.Add(OnlyOpen(ground, 0, clear));
        }

        // First fan that's wide enough, or the widest one if none are. Index is which source it came from
        (FanResult Result, int Index)? Best(IEnumerable<float?[]> sources)
        {
            (FanResult Result, int Index)? best = null;
            int index = -1;
            foreach (var heights in sources)
            {
                index++;
                if (PickFan(nodePos, heights, distances, options) is not { } result)
                    continue;
                if (result.Arc >= DecentArc)
                    return (result, index);
                if (best == null || result.Arc > best.Value.Result.Arc)
                    best = (result, index);
            }
            return best;
        }

        // Nodes are often sunk into their tree or rock a bit, which blocks the view from everywhere.
        // Ignoring the last stretch before the node gets around that, and a wall is normally thicker.
        // Under open sky it can't be the inside of the rock, so there it's safe to ignore a bit more.
        var hasGround = Enumerable.Range(0, Circle).Select(i => grounds.Any(g => g[i] != null)).ToArray();
        var isOpen = Enumerable.Range(0, Circle).Select(i => candidates.Any(c => c[i] != null)).ToArray();
        var isRoomy = candidates[0].Select(h => h.HasValue).ToArray();
        var noPath = new bool[Circle];

        // When collision only stops lines from one side, the inside of a rock can be told apart from a real roof,
        // and there's nothing wrong with standing under a tree. Otherwise a roof might just as well be a rock.
        bool roofIsFine = CollisionIsOneSided(grounds, clear);
        var cover = FindCover(grounds, clear);
        var views = new Dictionary<float, bool[]>();
        bool[] View(float ignored) =>
            views.TryGetValue(ignored, out var view) ? view : views[ignored] = CanSeeNode(nodePos, grounds, ignored, clear);

        if (reach == null)
            return WithReport(Select());

        // Leave out what can't be reached and pick again, until everything in the fan can be
        (FanResult Result, int Tier)? first = null;
        for (int attempt = 0; attempt < MaxReachAttempts; attempt++)
        {
            if (Select() is not { } picked)
                break;
            first ??= picked;
            if (DropUnreachable(picked.Result, grounds, candidates, noPath, reach))
                return WithReport(picked);
        }
        return first is { } unconfirmed ? WithReport((unconfirmed.Result with { Reachable = false }, UnreachableTier)) : null;

        (FanResult Result, int Tier)? WithReport((FanResult Result, int Tier)? fan) =>
            fan is { } f ? (f.Result with { Report = Describe() }, f.Tier) : null;

        string Describe()
        {
            var visible = View(1f);
            var parts = new List<string>();
            int from = 0;
            for (int i = 0; i < Circle; i++)
            {
                if (i < Circle - 1 && Reason(i) == Reason(i + 1))
                    continue;
                parts.Add($"{from}-{i} {Reason(i)}");
                from = i + 1;
            }
            return string.Join("\n", parts);

            string Reason(int i) =>
                !hasGround[i] ? "no usable ground"
                : !isOpen[i] ? "something in the way"
                : cover[i] == Cover.Inside ? "inside something"
                : !visible[i] ? "node blocked from view"
                : noPath[i] ? "no path"
                : cover[i] == Cover.Roof && !roofIsFine ? "covered"
                : !isRoomy[i] ? "fine but cramped"
                : cover[i] == Cover.Roof ? "good, under something"
                : "good";
        }

        (FanResult Result, int Tier)? Select()
        {
            FanResult? narrow = null;
            var openWorst = roofIsFine ? Cover.Roof : Cover.None;
            foreach (var (worst, ignoring, tier) in new[] { (openWorst, new[] { 0.1f, 0.5f, 1f }, 0), (openWorst, new[] { 2f }, BuriedTier), (Cover.Roof, new[] { 0.1f, 0.5f }, CoveredTier) })
            {
                // Deep inside a rock nothing nearby can see the node, so then the rock itself gets ignored.
                // That could also be a wall, so not when there's a narrow fan that does see it.
                if (tier == BuriedTier && narrow?.Arc >= SliverArc)
                    continue;

                foreach (var ignored in ignoring)
                {
                    var visible = View(ignored);
                    if (Best(candidates.Select(heights => heights.Select((h, i) => visible[i] && cover[i] <= worst ? h : null).ToArray())) is not { } found)
                        continue;
                    if (found.Result.Arc >= DecentArc)
                        return (found.Result, found.Index + tier);
                    if (tier != BuriedTier && (narrow == null || found.Result.Arc > narrow.Arc))
                        narrow = found.Result;
                }
            }

            // A narrow fan on the right side still beats a wide one behind the wall
            if (narrow?.Arc >= SliverArc)
                return (narrow, NarrowTier);

            return Best(candidates.Concat(grounds.Select(ground => ground.Select(g => g?.Highest).ToArray()))) is { } any
                ? (any.Result, BlockedTier)
                : null;
        }
    }

    // Tries a spot every so many degrees. True if all of them can be reached, otherwise the angles around the ones that can't are taken out.
    private static bool DropUnreachable(FanResult fan, List<Ground?[]> grounds, List<float?[]> candidates, bool[] noPath, ReachCheck reach)
    {
        int start = (int)fan.Fan.Fan_StartAngle;
        int steps = Math.Max(1, (int)MathF.Ceiling((fan.Arc - 1f) / ReachStep));
        var offsets = Enumerable.Range(0, steps + 1).Select(i => (fan.Arc - 1) * i / steps).Distinct().ToList();

        var spots = new List<Vector3>();
        var angles = new List<int>();
        foreach (var offset in offsets)
        {
            int index = (start + offset) % Circle;
            if (grounds.Select(g => g[index]).FirstOrDefault(g => g != null) is not { } ground)
                continue;
            spots.Add(ground.Far);
            angles.Add(offset);
        }

        var results = reach(spots);
        if (results.All(reached => reached))
            return true;

        int around = (int)MathF.Ceiling((fan.Arc - 1f) / steps / 2f);
        for (int i = 0; i < results.Length; i++)
        {
            if (results[i])
                continue;

            for (int offset = Math.Max(0, angles[i] - around); offset <= Math.Min(fan.Arc - 1, angles[i] + around); offset++)
            {
                int index = (start + offset) % Circle;
                noPath[index] = true;
                foreach (var heights in candidates)
                    heights[index] = null;
                foreach (var ground in grounds)
                    ground[index] = null;
            }
        }
        return false;
    }

    private static bool CollisionIsOneSided(List<Ground?[]> grounds, ClearCheck clear) =>
        CollisionIsOneSided(Enumerable.Range(0, grounds[0].Length)
            .Where(i => i % 5 == 0)
            .Select(i => grounds.Select(g => g[i]).FirstOrDefault(g => g != null)?.Near)
            .OfType<Vector3>().ToList(), clear);

    // Looks at the ground from below: if a line can go up through it but not down, collision only works from the front
    internal static bool CollisionIsOneSided(IReadOnlyList<Vector3> spots, ClearCheck clear)
    {
        var lines = new List<(Vector3 From, Vector3 To)>();
        foreach (var spot in spots)
        {
            var above = spot + new Vector3(0, GroundTolerance, 0);
            var below = spot - new Vector3(0, GroundTolerance, 0);
            lines.Add((above, below));
            lines.Add((below, above));
        }
        if (lines.Count == 0)
            return false;

        var results = clear(lines);
        int oneSided = 0, solid = 0;
        for (int i = 0; i < results.Length; i += 2)
        {
            if (results[i])
                continue;
            solid++;
            if (results[i + 1])
                oneSided++;
        }
        return solid > 0 && oneSided >= solid * 0.8f;
    }

    // Per angle, the worst of what's above the near and far edge
    private static Cover[] FindCover(List<Ground?[]> grounds, ClearCheck clear)
    {
        var cover = new Cover[grounds[0].Length];
        var spots = new List<Vector3>();
        var owners = new List<int>();
        for (int i = 0; i < cover.Length; i++)
        {
            if (grounds.Select(g => g[i]).FirstOrDefault(g => g != null) is not { } ground)
                continue;
            spots.Add(ground.Near);
            spots.Add(ground.Far);
            owners.Add(i);
            owners.Add(i);
        }

        var found = FindCover(spots, clear);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] > cover[owners[i]])
                cover[owners[i]] = found[i];
        }
        return cover;
    }

    // What's above each spot. A rock's top stops a line coming down, but not one going up from inside it,
    // while a real roof stops both. Goes up in steps because only the first thing overhead matters, a cave has rocks too.
    internal static Cover[] FindCover(IReadOnlyList<Vector3> spots, ClearCheck clear)
    {
        var cover = new Cover[spots.Count];
        if (spots.Count == 0)
            return cover;

        int steps = SkySteps.Length - 1;
        var lines = new List<(Vector3 From, Vector3 To)>();
        foreach (var spot in spots)
        {
            for (int step = 0; step < steps; step++)
            {
                var low = spot + new Vector3(0, SkySteps[step], 0);
                var high = spot + new Vector3(0, SkySteps[step + 1], 0);
                lines.Add((high, low));
                lines.Add((low, high));
            }
        }

        var results = clear(lines);
        for (int i = 0; i < cover.Length; i++)
        {
            for (int step = 0; step < steps; step++)
            {
                int line = (i * steps + step) * 2;
                bool downClear = results[line], upClear = results[line + 1];
                if (downClear && upClear)
                    continue;

                cover[i] = upClear ? Cover.Inside : Cover.Roof;
                break;
            }
        }
        return cover;
    }

    // Per angle, whether nothing solid sits between the node and the fan. Checked both ways, since walls can be solid from one side only.
    private static bool[] CanSeeNode(Vector3 nodePos, List<Ground?[]> grounds, float ignored, ClearCheck clear)
    {
        var visible = new bool[grounds[0].Length];
        var lines = new List<(Vector3 From, Vector3 To)>();
        var owners = new List<int>();
        for (int i = 0; i < visible.Length; i++)
        {
            // Raised lookups can land on something else than level ones, the lowest one is the fairest to look from
            if (grounds.Select(g => g[i]).FirstOrDefault(g => g != null) is not { } ground)
                continue;

            visible[i] = true;
            var eye = ground.Far + new Vector3(0, 1.5f, 0);
            var node = nodePos + new Vector3(0, 1f, 0);
            var target = node + Vector3.Normalize(eye - node) * ignored;
            lines.Add((eye, target));
            lines.Add((target, eye));
            owners.Add(i);
            owners.Add(i);
        }

        if (lines.Count == 0)
            return visible;

        var results = clear(lines);
        for (int i = 0; i < results.Length; i++)
            visible[owners[i]] &= results[i];
        return visible;
    }

    // A body has to fit between the near and far edge.
    // Starts at the near edge, what's between that and the node is up to CanSeeNode.
    private static float?[] OnlyOpen(Ground?[] ground, float buffer, ClearCheck clear)
    {
        var lines = new List<(Vector3 From, Vector3 To)>();
        var owners = new List<int>();
        for (int i = 0; i < ground.Length; i++)
        {
            if (ground[i] is not { } g)
                continue;

            var knee = new Vector3(0, 0.5f, 0);
            var head = new Vector3(0, 1.5f, 0);
            lines.Add((g.Near + knee, g.Far + knee));
            lines.Add((g.Near + head, g.Far + head));
            owners.Add(i);
            owners.Add(i);
            foreach (var line in BufferLines(g.Near + knee, g.Far + knee, buffer).Concat(BufferLines(g.Near + head, g.Far + head, buffer)))
            {
                lines.Add(line);
                owners.Add(i);
            }
        }

        var heights = ground.Select(g => g?.Highest).ToArray();
        if (lines.Count == 0)
            return heights;

        var results = clear(lines);
        for (int i = 0; i < results.Length; i++)
        {
            if (!results[i])
                heights[owners[i]] = null;
        }
        return heights;
    }

    // Floor along this angle, or null if any of the distances has nothing usable
    private static Ground? FindGround(Vector3 nodePos, int angle, float[] distances, float allowedAbove, FloorLookup floor)
    {
        float highest = float.MinValue;
        Vector3? near = null, previous = null;
        foreach (var distance in distances)
        {
            var point = PointOnFan(nodePos, angle, distance) + new Vector3(0, allowedAbove, 0);
            if (floor(point, FloorRange) is not { } found)
                return null;

            // Asking for a floor can still hand back one above us when there's nothing underneath
            float gap = MathF.Min(MaxHeightGap, MathF.Sqrt(MaxGatherDistance * MaxGatherDistance - distance * distance));
            if (found.Y > point.Y + 0.05f || found.Y < nodePos.Y - gap)
                return null;
            if (previous.HasValue && MathF.Abs(found.Y - previous.Value.Y) > StepHeight)
                return null;

            near ??= found;
            previous = found;
            highest = MathF.Max(highest, found.Y);
        }
        return new(near!.Value, previous!.Value, highest);
    }

    /// <summary>
    /// Checks lines against the game's collision. Has to run on the framework thread.
    /// </summary>
    public static bool[] CheckClear(IReadOnlyList<(Vector3 From, Vector3 To)> lines) =>
        lines.Select(line => !IsBlocked(line.From, line.To)).ToArray();

    private static FanResult? PickFan(Vector3 nodePos, float?[] heights, float[] distances, FanOptions options)
    {
        var runs = FindRuns(heights);
        if (runs.Count == 0)
            return null;

        var (start, length) = runs.MaxBy(r => r.Length);
        if (options.Side == FanSide.ClosestToPlayer)
        {
            float player = Wrap(options.PlayerAngle);
            var decent = runs.Where(r => r.Length >= DecentArc).ToList();
            (start, length) = (decent.Count > 0 ? decent : runs).MinBy(r => GapToRun(player, r.Start, r.Length));

            int width = Math.Clamp(options.MaxArc, 1, length);
            if (width < length)
            {
                bool fullCircle = length == Circle;
                float ahead = Wrap(player - start);
                // Player is outside the run: line up with whichever end is nearer
                if (!fullCircle && ahead > length - 1)
                    ahead = ahead - (length - 1) < 360 - ahead ? length - 1 : 0;

                int offset = (int)MathF.Round(ahead - width / 2f);
                start = (start + (fullCircle ? offset + 360 : Math.Clamp(offset, 0, length - width))) % 360;
                length = width;
            }
        }

        float highest = float.MinValue;
        for (int i = 0; i < length; i++)
            highest = MathF.Max(highest, heights[(start + i) % heights.Length]!.Value);

        var fan = new FanInfo
        {
            Fan_StartAngle = start % Circle,
            Fan_EndAngle = (start + length - 1) % Circle,
            Fan_DistanceMin = distances[0],
            Fan_DistanceMax = distances[^1],
            Fan_Height = highest > nodePos.Y && !options.StayLevel ? MathF.Round(highest - nodePos.Y + 0.2f, 2) : 0f,
        };
        return new(fan, length, heights.Count(h => h.HasValue));
    }

    // Unbroken stretches of usable angles. A missing angle or a sudden step in height ends one.
    private static List<(int Start, int Length)> FindRuns(float?[] heights)
    {
        bool Joined(int a, int b) =>
            heights[a] is { } first && heights[b] is { } second && MathF.Abs(first - second) <= StepHeight;

        // Start right after a break so that no stretch gets cut in half at north
        int origin = Enumerable.Range(0, Circle).FirstOrDefault(i => !Joined((i + Circle - 1) % Circle, i), -1);
        if (origin < 0)
            return [(0, Circle)];

        var runs = new List<(int Start, int Length)>();
        int length = 0;
        for (int i = 0; i < Circle; i++)
        {
            int index = (origin + i) % Circle;
            if (!heights[index].HasValue)
                continue;

            length++;
            if (i == Circle - 1 || !Joined(index, (index + 1) % Circle))
            {
                runs.Add(((index - length + 1 + Circle) % Circle, length));
                length = 0;
            }
        }
        return runs;
    }

    private static float GapToRun(float angle, int start, int length)
    {
        float ahead = Wrap(angle - start);
        return ahead <= length - 1 ? 0 : MathF.Min(ahead - (length - 1), 360 - ahead);
    }

    private static bool IsBlocked(Vector3 from, Vector3 to)
    {
        var line = to - from;
        return BGCollisionModule.RaycastMaterialFilter(from, Vector3.Normalize(line), out _, line.Length());
    }

    public static Vector3 PointOnFan(Vector3 center, float fanAngle, float distance)
    {
        float rad = (180f - fanAngle) * (MathF.PI / 180f);
        return new(center.X + distance * MathF.Sin(rad), center.Y, center.Z + distance * MathF.Cos(rad));
    }

    /// <summary>Direction from the node to a position, in fan degrees</summary>
    public static float AngleTo(Vector3 nodePos, Vector3 position) =>
        Wrap(180f - MathF.Atan2(position.X - nodePos.X, position.Z - nodePos.Z) * (180f / MathF.PI));

    private static float Wrap(float angle) => (angle % 360f + 360f) % 360f;
}
