using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ICE.Scheduler;

// A cycle lasts for one run. A temporarily unavailable board is retried after
// every other class has had a chance, while finished classes leave the queue.
internal sealed class ClassCycle
{
    private readonly Queue<uint> jobs;
    private readonly HashSet<uint> waiting = new();
    internal uint Current => jobs.Count > 0 ? jobs.Peek() : 0;
    internal bool RotateAfterMission { get; set; }

    private readonly (uint Territory, Vector3 Position)? craftingSpot;

    internal Vector3? CraftingSpot(uint territory) =>
        craftingSpot is { } spot && spot.Territory == territory ? spot.Position : null;

    internal ClassCycle(IEnumerable<uint> priority, uint equipped, uint territory, Vector3 position)
    {
        if (equipped is >= 8 and <= 15)
            craftingSpot = (territory, position);
        jobs = new Queue<uint>(priority.Prepend(equipped)
            .Where(job => job is >= 8 and <= 18).Distinct());
    }

    internal void Finished()
    {
        waiting.Remove(jobs.Dequeue());
        RotateAfterMission = false;
    }

    internal void Rotate()
    {
        jobs.Enqueue(jobs.Dequeue());
        RotateAfterMission = false;
    }

    internal bool WaitForBoard()
    {
        waiting.Add(Current);
        Rotate();
        if (waiting.Count != jobs.Count) return false;
        waiting.Clear();
        return true;
    }

    internal void StartedMission(bool rotate)
    {
        waiting.Clear();
        RotateAfterMission = rotate;
    }
}
