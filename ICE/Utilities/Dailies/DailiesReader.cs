using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Text;
using System.Text.RegularExpressions;

namespace ICE.Utilities.Dailies;

/// <summary>
/// Read-only access to the game windows the Dailies mode needs (indices from an in-game dump, EN client):
/// - WKSAchievement (Stellar Successes): AtkValues [2] daily target, [5] points (number),
///   [6] "N Daily Success Points". Done = points >= target.
/// - WKSHud: [2]/[3] Cosmocredit current/cap, [6]/[7] moon credit current/cap, [10]/[11] Dronebits current/cap.
/// </summary>
public static unsafe class DailiesReader
{
    public const string AchievementAddon = "WKSAchievement";

    private const int Achievement_Target = 2;
    private const int Achievement_PointsInt = 5;
    private const int Achievement_Points = 6;        // "N Daily Success Points"

    private static readonly Regex LeadingNumber = new(@"^\s*([\d,\.]+)", RegexOptions.Compiled);

    // ---------- Stellar Successes ----------

    public record SuccessInfo(int Target, int Points)
    {
        public bool IsDone => Target > 0 && Points >= Target;
    }

    /// <summary>Today's Stellar Successes points and target, while the window is open.</summary>
    public static bool TryReadSuccesses(out SuccessInfo info)
    {
        info = null!;
        if (!TryGetReadyAddon(AchievementAddon, out var addon) || addon->AtkValuesCount <= Achievement_Points)
            return false;

        var target = (int)addon->AtkValues[Achievement_Target].UInt;
        // [5] is the points as a plain number (language-independent); fall back to parsing "N Daily Success Points".
        var points = (int)addon->AtkValues[Achievement_PointsInt].UInt;
        if (points == 0)
            points = ParseLeadingInt(ValueToString(addon->AtkValues[Achievement_Points])) ?? 0;

        info = new SuccessInfo(target, points);
        return true;
    }

    // ---------- Dronebits (WKSHud) ----------

    /// <summary>Dronebits current / cap from the Cosmic HUD (AtkValues [10] / [11], seen in dumps).</summary>
    public static bool TryReadDronebits(out int current, out int cap)
    {
        current = cap = 0;
        if (!TryGetReadyAddon("WKSHud", out var addon) || addon->AtkValuesCount <= 11)
            return false;
        current = (int)addon->AtkValues[10].UInt;
        cap = (int)addon->AtkValues[11].UInt;
        return cap > 0;
    }

    /// <summary>Cosmocredit [2]/[3] and this moon's credit [6]/[7], current / cap, from the Cosmic HUD (seen in dumps).</summary>
    public static bool TryReadCredits(out int cosmo, out int cosmoCap, out int moon, out int moonCap)
    {
        cosmo = cosmoCap = moon = moonCap = 0;
        if (!TryGetReadyAddon("WKSHud", out var addon) || addon->AtkValuesCount <= 7)
            return false;
        cosmo = (int)addon->AtkValues[2].UInt;
        cosmoCap = (int)addon->AtkValues[3].UInt;
        moon = (int)addon->AtkValues[6].UInt;
        moonCap = (int)addon->AtkValues[7].UInt;
        return cosmoCap > 0;
    }

    // ---------- helpers ----------

    private static bool TryGetReadyAddon(string name, out AtkUnitBase* addon)
        => GenericHelpers.TryGetAddonByName<AtkUnitBase>(name, out addon) && GenericHelpers.IsAddonReady(addon);

    // Low 5 bits are the base type; 0x20 is the "managed" flag.
    private static int BaseType(AtkValue v) => (int)v.Type & 0x1F;

    private static string ValueToString(AtkValue v)
    {
        try
        {
            if (BaseType(v) == (int)AtkValueType.String)
                return v.String.AsReadOnlySeStringSpan().ToString();
            return v.GetValueAsString();
        }
        catch (Exception ex)
        {
            return $"<error: {ex.Message}>";
        }
    }

    private static int? ParseLeadingInt(string text)
    {
        if (string.IsNullOrEmpty(text))
            return null;
        var m = LeadingNumber.Match(text);
        if (!m.Success)
            return null;
        var digits = new StringBuilder();
        foreach (var c in m.Groups[1].Value)
            if (char.IsDigit(c))
                digits.Append(c);
        return int.TryParse(digits.ToString(), out var n) ? n : null;
    }
}
