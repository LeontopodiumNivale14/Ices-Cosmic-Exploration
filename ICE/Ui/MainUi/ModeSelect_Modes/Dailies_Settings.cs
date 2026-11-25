using ECommons.GameHelpers;
using ICE.ConfigFiles;
using ICE.Utilities.Dailies;

namespace ICE.Ui.MainUi.ModeSelect_Modes
{
    /// <summary>
    /// Dailies mode settings, shown under the mode list when Dailies is selected: perk priorities and the
    /// hard-mission opt-in (per character), and whether DoL relics wait for the max research bonus.
    /// </summary>
    internal static class Dailies_Settings
    {
        public static void Draw()
        {
            DrawPerks();
            DrawHardMissions();
            DrawDoLAtMaxBonus();
        }

        /// <summary>This character's override entry, created on first change (same store as Character Settings).</summary>
        private static Config.CharacterOverride OverrideFor(ulong cid)
        {
            if (!C.CharacterOverrides.TryGetValue(cid, out var ov))
                C.CharacterOverrides[cid] = ov = new Config.CharacterOverride();
            return ov;
        }

        internal static bool IsPerksOverridden()
            => C.CharacterOverrides.TryGetValue((ulong)Player.CID, out var ov) && ov.Dailies_Perks != null;

        /// <summary>Per-character perk priorities: reorder with the arrows, tick to enable.</summary>
        private static void DrawPerks()
        {
            var cid = (ulong)Player.CID;
            if (cid == 0)
                return;

            var entries = DailiesPerks.Parse(Char_Info.Dailies_Perks);
            var changed = false;
            ImGui.Text($"Perk priorities (this character{(IsPerksOverridden() ? "" : ", using default")}): top decides, lower ones break ties");
            for (var i = 0; i < entries.Count; i++)
            {
                ImGui.PushID($"perk{i}");
                var e = entries[i];
                var enabled = e.Enabled;
                if (ImGui.ArrowButton("up", ImGuiDir.Up) && i > 0)
                {
                    (entries[i - 1], entries[i]) = (entries[i], entries[i - 1]);
                    changed = true;
                }
                ImGui.SameLine();
                if (ImGui.ArrowButton("down", ImGuiDir.Down) && i < entries.Count - 1)
                {
                    (entries[i + 1], entries[i]) = (entries[i], entries[i + 1]);
                    changed = true;
                }
                ImGui.SameLine();
                if (ImGui.Checkbox($"{i + 1}. {e.Perk}", ref enabled))
                {
                    entries[i] = e with { Enabled = enabled };
                    changed = true;
                }
                ImGui.SameLine();
                ImGui.TextDisabled(PerkHelp(e.Perk));
                ImGui.PopID();
            }
            if (IsPerksOverridden())
            {
                if (ImGui.SmallButton("Reset to default"))
                {
                    C.CharacterOverrides[cid].Dailies_Perks = null;
                    C.Save();
                }
            }

            if (changed)
            {
                var ov = OverrideFor(cid);
                ov.Dailies_Perks = DailiesPerks.Format(entries);
                C.Save();
            }
        }

        /// <summary>Per-character opt-in for provisional / EX / EX+ missions; sub-options only when allowed.</summary>
        private static void DrawHardMissions()
        {
            var cid = (ulong)Player.CID;
            if (cid == 0)
                return;
            var h = DailiesHardMissions.Current();
            var changed = false;

            changed |= ImGui.Checkbox("Allow provisional / EX / EX+ missions (this character)", ref h.Allowed);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Only if you know this character can gold them (gear, melds, soul crystal, food/tincture).\nA miss costs an extra mission; a failed mission is skipped for the rest of the run.\nProvisional missions are the only source of Exploration Tokens.");
            if (h.Allowed)
            {
                ImGui.Indent();
                changed |= ImGui.Checkbox("A-rank provisionals (DoH)", ref h.ProvisionalA);
                var wasDoL = h.DoL;
                changed |= ImGui.Checkbox("DoL provisionals and EX / EX+ on these classes:", ref h.DoL);
                if (h.DoL && !wasDoL && h.DoLJobs.Count == 0)
                    h.DoLJobs.UnionWith(DailiesHardMissions.DoLJobsAll);
                if (h.DoL)
                {
                    foreach (var job in DailiesHardMissions.DoLJobsAll)
                    {
                        ImGui.SameLine();
                        var on = h.DoLJobs.Contains(job);
                        if (ImGui.Checkbox($"{(Job)job}##dol", ref on))
                        {
                            if (on) h.DoLJobs.Add(job); else h.DoLJobs.Remove(job);
                            changed = true;
                        }
                    }
                }
                changed |= ImGui.Checkbox("DoH EX (provisional or not)", ref h.DoHEx);
                changed |= ImGui.Checkbox("DoH EX+ on these classes:", ref h.DoHExPlus);
                if (h.DoHExPlus)
                {
                    foreach (var job in DailiesHardMissions.DoHJobs)
                    {
                        ImGui.SameLine();
                        var on = h.ExPlusJobs.Contains(job);
                        if (ImGui.Checkbox($"{(Job)job}##explus", ref on))
                        {
                            if (on) h.ExPlusJobs.Add(job); else h.ExPlusJobs.Remove(job);
                            changed = true;
                        }
                    }
                }
                // Only meaningful when gold completion is a goal, so only shown with the Gold perk enabled.
                if (DailiesPerks.Current().Contains(DailiesPerk.Gold))
                {
                    ImGui.Text("Skip if golded:");
                    if (ImGui.IsItemHovered())
                    {
                        // Name the character's other enabled perks, the reasons a golded mission would otherwise be repeated.
                        var others = DailiesPerks.Current()
                            .Where(x => x != DailiesPerk.Gold).Select(x => x.ToString().ToLowerInvariant()).ToList();
                        var why = others.Count == 0 ? "" : $" for {string.Join(", ", others)}";
                        ImGui.SetTooltip($"Ticked classes: their provisional / EX / EX+ missions are offered only while ungolded,\nnot repeated{why} once golded.");
                    }
                    foreach (var job in DailiesHardMissions.DoHJobs.Concat(DailiesHardMissions.DoLJobsAll))
                    {
                        ImGui.SameLine();
                        var on = h.GoldOnlyJobs.Contains(job);
                        if (ImGui.Checkbox($"{(Job)job}##goldonly", ref on))
                        {
                            if (on) h.GoldOnlyJobs.Add(job); else h.GoldOnlyJobs.Remove(job);
                            changed = true;
                        }
                    }
                }
                ImGui.Unindent();
            }

            if (changed)
            {
                var ov = OverrideFor(cid);
                ov.Dailies_HardMissions = h.Format();
                C.Save();
            }
        }

        private static string PerkHelp(DailiesPerk perk) => perk switch
        {
            DailiesPerk.Relic => "class by relic bonus, mission by research value (scarcer types weigh more)",
            DailiesPerk.Gold => "ungolded first, crits that are up; above Credit/Dronebits: also ungolded D-B and dual-class",
            DailiesPerk.Credit => "keep the chain, then most Cosmocredit / moon credit",
            DailiesPerk.Tokens => DailiesHardMissions.Current().Allowed
                ? "most Exploration Tokens (from provisional missions)"
                : "most Exploration Tokens — needs provisional missions allowed below",
            DailiesPerk.Leveling => "classes below 100, most XP first; above Credit/Dronebits: may break the chain, else only at 0 golds",
            DailiesPerk.Dronebits => "keep the chain (bits need 1+ golds), then most Dronebits; ignored at the cap",
            _ => "",
        };

        private static void DrawDoLAtMaxBonus()
        {
            var atMaxBonus = C.Dailies_DoLAtMaxBonus;
            if (ImGui.Checkbox("Level DoL relics on max research bonus (150%)", ref atMaxBonus))
            {
                C.Dailies_DoLAtMaxBonus = atMaxBonus;
                C.Save();
            }
        }
    }
}
