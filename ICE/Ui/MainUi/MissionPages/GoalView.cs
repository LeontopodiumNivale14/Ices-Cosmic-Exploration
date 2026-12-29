using ICE.Scheduler;
using ICE.Scheduler.Tasks;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>
/// Where your goals are at + what's next for them, for everything that shows it (the Goals page, My Missions, and the overlay). <br></br>
/// It asks GoalOrder for all of it, same as the scheduler does. Only gets checked once a second
/// </summary>
internal static class GoalView
{
    public static List<GoalStatus> Goals { get; private set; } = new();
    public static GoalStatus? Working { get; private set; }
    public static UpNext Next { get; private set; } = new("Up next", string.Empty);

    /// <summary>Everything on the board, best one first. Null = the game isn't showing it right now</summary>
    public static List<GoalExplain>? Board { get; private set; }

    /// <summary>The missions on this planet that your goals could use, and the first goal that would</summary>
    public static Dictionary<uint, GoalStatus> Used { get; private set; } = new();

    /// <summary>The goals that also get something out of the mission that's next (or the one that you're on)</summary>
    private static HashSet<int> AlsoMoving = new();

    private static long NextRefresh;

    public static void SetDirty()
    {
        NextRefresh = 0;
        MissionPlan.SetDirty();
    }

    public static void Refresh()
    {
        MissionData.Refresh();

        var now = Environment.TickCount64;
        if (now < NextRefresh)
            return;
        NextRefresh = now + 1000;

        AgendaGoals.FillInPlanets();
        var who = Task_Goals.Running ? MissionPlayer.Real(Mission_Settings.SelectedJob) : MissionData.Who;
        var order = Task_Goals.For(who);
        Goals = order.Goals;
        Working = order.Working;
        Used = order.UsedHere();

        var canSee = !who.Pretend && MissionData.CanSeeBoard && Working != null && Working.Planet == who.Territory && MissionOrder.BoardIsFor(Working.Job, MissionData.Board.Basic);
        Board = canSee ? order.Explain(MissionData.Board) : null;
        Next = GetUpNext(order, who);

        var mission = CosmicHelper.CurrentLunarMission != 0 ? CosmicHelper.CurrentLunarMission : Next.MissionId;
        AlsoMoving = Working == null ? [] : order.AlsoHelps(Working, mission).Select(x => x.Number).ToHashSet();
    }

    private static UpNext GetUpNext(GoalOrder order, MissionPlayer who)
    {
        const string cantTell = "Can't tell what's next";

        if (Mission_Settings.RelicRun != null)
            return new("Busy with something else", "A different plugin started a relic run, so your goals have to wait until that's over.");
        if (Goals.Count == 0)
            return new("No goals yet", "Add one down below, and it'll go for the ones on top first.");
        if (!who.Pretend && CosmicHelper.CurrentLunarMission is var current && current != 0)
        {
            return new("Running now", Mission_Settings.LastPick is { } last && last.MissionId == current
                ? $"{last.Reason}." : "I didn't pick this one. It was either grabbed by hand, or before the plugin got loaded.", current);
        }
        if (Task_Travel.ChangingPlanet)
            return new(cantTell, "It checks the board once it gets there.");
        if (!who.Pretend && !PlayerHelper.IsInCosmicZone())
            return new(cantTell, "You're not on one of the planets right now.");

        if (Working is not { } working)
        {
            var left = Goals.Where(x => !x.Done).ToList();
            return left.Count == 0 ? new("All done", "All of your goals are done.")
                : left.Any(x => x.Later) ? new("Nothing's available yet", "It'll wait until one of the missions for your goals is up.")
                : new("Nothing to run", "None of your goals can run right now, so it'd stop right away. The list says why for each of them.");
        }

        var goal = $"goal {working.Number} ({working.Title}, {CosmicHelper.GetJobName(working.Job)})";
        if (working.Planet != who.Territory)
            return new("Going to a different planet", $"There's nothing here that moves {goal}, so it goes to {MoonRegistery.GetDisplayName(working.Planet)} for it.");
        if (who.Pretend)
            return new("Can't preview what's next", $"The mission board is still your real one, so there's no telling what it'd grab. It'd be for {goal}.");
        if (order.TurninIsNext)
            return new("Turning in the tool", $"The {CosmicHelper.GetJobName(working.Job)} tool has all of the xp for the next stage, and {goal} needs that.");
        if (!MissionData.CanSeeBoard)
            return new(cantTell, $"It'll be for {goal}. The game only shows what's available while the mission window is open. Open it, or just hit Start.");
        if (Board == null)
            return new(cantTell, $"It'll be for {goal}. The mission window isn't on {CosmicHelper.GetJobName(working.Job)} right now, so I can't see those missions.");

        if (order.Pick(MissionData.Board) is { } pick)
            return new("Up next", $"{pick.Reason}.", pick.MissionId);
        return order.WorthRerollingFor(working, MissionData.Board.Basic).Values.Any(x => x.Count > 0)
            ? new("Nothing good on the board", $"It'll reroll the {CosmicHelper.GetJobName(working.Job)} missions until there's something worth it for {goal}.")
            : new("Nothing's available yet", $"There's only weather/timed missions + red alerts for {goal}, and none of those are up.");
    }

    /// <summary>The text on the right side of a goal</summary>
    public static (string Text, Vector4? Color) StateOf(GoalStatus status)
    {
        if (status.Done)
            return ("Done", MissionUi.Green);
        if (status.Problem != null)
            return (status.Later ? "Waiting, nothing for it is up" : $"Skipped: {status.Problem}", MissionUi.Orange);
        if (status.Number == Working?.Number)
            return (Task_Goals.Running ? "Working on this" : "Goes first", MissionUi.Green);
        if (AlsoMoving.Contains(status.Number))
            return ("Also moving", MissionUi.BoardColor);
        return (status.Goal.Type.IsPerClass() && status.Job != Working?.Job ? $"Waiting, needs {CosmicHelper.GetJobName(status.Job)}" : "Waiting", null);
    }
}
