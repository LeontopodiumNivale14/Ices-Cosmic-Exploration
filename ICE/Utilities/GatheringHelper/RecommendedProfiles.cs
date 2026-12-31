using System.Collections.Generic;
using static ICE.ConfigFiles.Config;

namespace ICE.Utilities.GatheringHelper;

/// <summary>What a miner/botanist mission scores on, which decides the skills that get used</summary>
public enum MissionKinds
{
    LimitedNodes,
    GatherX,
    TimeAttack,
    Chain_Scoring,
    Boon_Scoring,
    Chain_Boon,
    DualClass,
    GreaterReach_GatherX,
    GreaterReach_Boon,
    GreaterReach_Chain,
    GreaterReach_Boon_Chain,
}

/// <summary>
/// The gathering profiles that come with ICE. They only live in here and never in the config, so nobody can delete or edit them,
/// and a change to one reaches everyone with the next release.<br></br>
/// A mission with the profile id <see cref="Id"/> uses the one that fits its mission type.
/// </summary>
public static class RecommendedProfiles
{
    public const int Id = 0;

    /// <summary>One per mission type. Don't write to these.</summary>
    public static readonly IReadOnlyDictionary<MissionKinds, GatherProfile> All = new Dictionary<MissionKinds, GatherProfile>()
    {
        [MissionKinds.LimitedNodes] = Create("Limited Nodes", "BoonIncrease2", "YieldII", "BountifulYieldII", "FieldMasteryII", "FieldMasteryI", "FieldMasteryTemp"),
        [MissionKinds.GatherX] = Create("Gather X Amount", "YieldII", "BountifulYieldII"),
        [MissionKinds.TimeAttack] = Create("Timed Missions", "YieldII", "BountifulYieldII"),
        [MissionKinds.Chain_Scoring] = Create("Chained", "BonusIntegrity"),
        [MissionKinds.Boon_Scoring] = Create("Boon", "BoonIncrease2", "BonusIntegrity"),
        [MissionKinds.Chain_Boon] = Create("Chained + Boon", "BoonIncrease2", "BoonIncrease1", "BonusIntegrity"),
        [MissionKinds.DualClass] = Create("Dual Class", "BoonIncrease2", "BoonIncrease1", "YieldII", "BountifulYieldII"),
        [MissionKinds.GreaterReach_GatherX] = Create("Greater Reach [Gather X]", "YieldII", "BonusIntegrity"),
        [MissionKinds.GreaterReach_Boon] = Create("Greater Reach [Boon]", "BoonIncrease2", "BoonIncrease1", "BonusIntegrity"),
        [MissionKinds.GreaterReach_Chain] = Create("Greater Reach [Chain]", "BonusIntegrity"),
        [MissionKinds.GreaterReach_Boon_Chain] = Create("Greater Reach [Boon + Chain]", "BoonIncrease2", "BoonIncrease1", "BonusIntegrity"),
    };

    /// <summary>The GP amounts and everything else are the defaults from <see cref="GatherBuffs"/></summary>
    private static GatherProfile Create(string name, params string[] skills)
    {
        var profile = new GatherProfile { Id = Id, Name = name };
        foreach (var skill in skills)
            profile.GatherBuffs.Buffs[skill].Enabled = true;

        return profile;
    }

    public static GatherProfile For(MissionAttributes attrs) => All[GetKind(attrs)];

    /// <summary>The profile that a mission really uses. A profile that's gone counts as recommended.</summary>
    public static GatherProfile Resolve(int profileId, MissionAttributes attrs)
        => profileId != Id && C.GatherProfiles.TryGetValue(profileId, out var profile) ? profile : For(attrs);

    /// <summary>Collectables + reducing have their own logic and don't look at profiles</summary>
    public static bool UsesProfile(MissionAttributes attrs)
        => attrs.HasFlag(MissionAttributes.Gather)
        && !attrs.HasFlag(MissionAttributes.Collectables)
        && !attrs.HasFlag(MissionAttributes.ReducedItems);

    public static MissionKinds GetKind(MissionAttributes attrs)
    {
        bool chain = attrs.HasFlag(MissionAttributes.Score_Chain);
        bool boon = attrs.HasFlag(MissionAttributes.Score_Boon);

        if (attrs.HasFlag(MissionAttributes.GreaterReach_Boon_Chain)) return MissionKinds.GreaterReach_Boon_Chain;
        if (attrs.HasFlag(MissionAttributes.GreaterReach_Chain)) return MissionKinds.GreaterReach_Chain;
        if (attrs.HasFlag(MissionAttributes.GreaterReach_Boon)) return MissionKinds.GreaterReach_Boon;
        if (attrs.HasFlag(MissionAttributes.GreaterReach_GatherX)) return MissionKinds.GreaterReach_GatherX;
        if (attrs.HasFlag(MissionAttributes.Limited)) return MissionKinds.LimitedNodes;
        if (attrs.HasFlag(MissionAttributes.Score_TimeRemaining)) return MissionKinds.TimeAttack;
        if (chain && boon) return MissionKinds.Chain_Boon;
        if (chain) return MissionKinds.Chain_Scoring;
        if (boon) return MissionKinds.Boon_Scoring;
        if (attrs.HasFlag(MissionAttributes.Craft)) return MissionKinds.DualClass;

        return MissionKinds.GatherX; // fallback: plain gather
    }

    /// <summary>0 is taken by recommended, so the player's own profiles start at 1</summary>
    public static int NextId(Dictionary<int, GatherProfile> profiles)
        => Math.Max(Id, profiles.Keys.DefaultIfEmpty(Id).Max()) + 1;

    public static GatherProfile Copy(GatherProfile source, string name)
    {
        var copy = new GatherProfile { Name = name };
        copy.GatherBuffs.BountifulMinItem = source.GatherBuffs.BountifulMinItem;
        foreach (var (skill, buff) in source.GatherBuffs.Buffs)
        {
            copy.GatherBuffs.Buffs[skill] = new()
            {
                Enabled = buff.Enabled,
                MinGp = buff.MinGp,
                MaxUse = buff.MaxUse,
                MinUsableDurability = buff.MinUsableDurability,
            };
        }

        return copy;
    }

    #region Moving over from the old profiles

    /// <summary>
    /// ICE used to copy its profiles into the config and assign those to the missions. This runs once, and puts every mission that
    /// still has the untouched copy on recommended. Anything that the player edited, made or picked by hand stays how it is.
    /// </summary>
    /// <param name="getAttributes">null = ICE doesn't know the mission</param>
    public static void MoveOldProfiles(Dictionary<int, GatherProfile> profiles, Dictionary<uint, MissionSettings> missions, Func<uint, MissionAttributes?> getAttributes)
    {
        // Default used to be a normal profile in slot 0, which is what recommended uses now
        if (profiles.Remove(Id, out var oldDefault) && oldDefault != null && !SameSkills(oldDefault, new()))
        {
            oldDefault.Name = "Old Default";
            profiles[NextId(profiles)] = oldDefault;
        }

        foreach (var (id, profile) in profiles.ToList())
        {
            // "Add Profile" never filled this in
            profile.Id = id;

            if (UntouchedKind(profile) is not { } kind)
                continue;

            bool stillUsed = false;
            foreach (var (missionId, mission) in missions)
            {
                if (mission == null || mission.GProfileId != id)
                    continue;

                if (getAttributes(missionId) is { } attrs && WasAssignedByIce(kind, attrs))
                    mission.GProfileId = Id;
                else
                    stillUsed = true;
            }

            if (!stillUsed)
                profiles.Remove(id);
        }
    }

    private static bool WasAssignedByIce(MissionKinds profileKind, MissionAttributes attrs)
    {
        if (!UsesProfile(attrs))
            return true; // Doesn't do anything there

        var kind = GetKind(attrs);

        // The button in the info window put the Gather X profile on the dual class missions
        return kind == profileKind || (kind == MissionKinds.DualClass && profileKind == MissionKinds.GatherX);
    }

    private static MissionKinds? UntouchedKind(GatherProfile profile)
    {
        foreach (var (kind, recommended) in All)
        {
            if (recommended.Name == profile.Name && SameSkills(recommended, profile))
                return kind;
        }

        return null;
    }

    private static bool SameSkills(GatherProfile a, GatherProfile b)
    {
        // A config from before a skill was added doesn't have it, which is the same as never touching it
        var defaults = new GatherBuffs().Buffs;
        return defaults.All(x =>
        {
            var first = a.GatherBuffs.Buffs.GetValueOrDefault(x.Key) ?? x.Value;
            var second = b.GatherBuffs.Buffs.GetValueOrDefault(x.Key) ?? x.Value;
            return first.Enabled == second.Enabled
                && first.MinGp == second.MinGp
                && first.MaxUse == second.MaxUse
                && first.MinUsableDurability == second.MinUsableDurability;
        });
    }

    #endregion
}
