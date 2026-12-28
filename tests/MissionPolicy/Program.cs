using System;
using System.Numerics;
using ICE.Scheduler;
using static ICE.Scheduler.ResearchAction;

int passed = 0;
void Check(string scenario, bool condition)
{
    if (!condition) throw new Exception(scenario);
    Console.WriteLine($"PASS  {scenario}");
    passed++;
}

ResearchAction Action(int stage = 8, int? target = null, bool loaded = true,
    bool ready = true, bool full = false, bool auto = false, bool bank = false) =>
    MissionPolicy.Research(stage, 9, target, loaded, ready, full, auto, bank);

Check("Missing research waits", Action(loaded: false) == Wait);
Check("Unobtained tool waits", Action(stage: 0) == Wait);
Check("Incomplete research continues", Action(ready: false) == Grind);
Check("Manual upgrade is the default", Action() == StopForUpgrade);
Check("Upgrade takes priority over banking", Action(auto: true, bank: true) == Upgrade);
Check("Bank only by request", Action(bank: true) == Grind);
Check("Banking ends at full XP", Action(bank: true, full: true) == StopForUpgrade);
Check("No upgrades past the moon cap", Action(stage: 9, auto: true) == Grind);
Check("Capped research stops", Action(stage: 9, full: true, auto: true) == Complete);
Check("Already above moon cap", Action(stage: 14, full: true) == Complete);
Check("Stage goal precedes upgrade", Action(target: 8, auto: true) == Complete);
Check("Unreachable stage stops", Action(target: 14) == Unreachable);
Check("Zero XP is valid", MissionPolicy.Deficit(0, 100) == 1);
Check("No division by zero", MissionPolicy.Deficit(0, 0) == 0);
Check("No negative priority", MissionPolicy.Deficit(120, 100) == 0);
Check("Rerolls disabled", !MissionPolicy.CanReroll(0, 0));
Check("Last allowed reroll", MissionPolicy.CanReroll(9, 10));
Check("Stop at limit", !MissionPolicy.CanReroll(10, 10));

Check("Focus admits matching job", MissionPolicy.MatchesFocus(8, 8));
Check("Focus excludes another agenda job", !MissionPolicy.MatchesFocus(8, 9));
Check("Focus excludes dual-class missions", !MissionPolicy.MatchesFocus(8, 8, 2));
Check("Clearing focus permits dual-class missions", MissionPolicy.MatchesFocus(0, 9, 2));
Check("Ordinary recipes inherit consumables by default", !MissionPolicy.SkipCraftConsumables(false, false, false));
Check("Restricted ordinary recipe skips both items", MissionPolicy.SkipCraftConsumables(true, false, false));
Check("Master mission permits standard recipes", !MissionPolicy.SkipCraftConsumables(true, true, false));
Check("Expert recipe outside Master permits items", !MissionPolicy.SkipCraftConsumables(true, false, true));
Check("Expert recipe in Master permits items", !MissionPolicy.SkipCraftConsumables(true, true, true));

var origin = new Vector3(-31, 7, 8);
var cycle = new ClassCycle([8, 9, 10, 8, 19], 9, 1237, origin);
Check("Start on a crafter remembers the spot", cycle.CraftingSpot(1237) == origin);
Check("A different moon never reuses the spot", cycle.CraftingSpot(999) == null);
var mixed = new ClassCycle([16, 10], 9, 1237, origin);
mixed.Finished();
mixed.Finished();
Check("A gathering detour preserves the crafter origin", mixed.Current == 10 && mixed.CraftingSpot(1237) == origin);
var gatheringStart = new ClassCycle([16, 9], 16, 1237, origin);
gatheringStart.Rotate();
Check("A gathering node is not a crafting spot", gatheringStart.CraftingSpot(1237) == null);
Check("Equipped class first", cycle.Current == 9);
cycle.StartedMission(false);
Check("Relic stays on its class", !cycle.RotateAfterMission);
cycle.Finished();
Check("Finished class leaves the rotation", cycle.Current == 8);
cycle.StartedMission(true);
Check("Standard rotates after a mission", cycle.RotateAfterMission);
cycle.Rotate();
Check("Rotating classes preserves the original spot", cycle.CraftingSpot(1237) == origin);
Check("Rotation uses job priority", cycle.Current == 10);
Check("Try another class before waiting", !cycle.WaitForBoard() && cycle.Current == 8);
Check("All boards unavailable waits once", cycle.WaitForBoard() && cycle.Current == 10);
cycle.Finished();
cycle.Finished();
Check("Cycle ends without duplicate jobs", cycle.Current == 0);

var progress = new ResearchProgress();
bool Next(uint job = 8, int xp = 10)
{
    progress.MissionStarted = true;
    return progress.Stalled(job, 2, xp);
}
Check("Initial snapshot", !progress.Stalled(8, 2, 10));
Check("Board retries do not count", !Next() && !progress.Stalled(8, 2, 10) && !Next());
Check("Three missions without gain stop", Next());
Check("XP gain resets the count", !Next(xp: 11));
Check("Agenda job switch resets the count", !Next(xp: 11) && !Next(xp: 11) && !Next(9, 11));
Console.WriteLine($"{passed} checks passed.");
