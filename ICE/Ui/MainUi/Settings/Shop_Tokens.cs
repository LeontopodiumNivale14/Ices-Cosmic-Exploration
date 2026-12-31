using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utility_Ex;

namespace ICE.Ui.MainUi.Settings;

/// <summary>Mount Tokens tab: tokens turn into booklets, and the booklets turn into the mount of that planet</summary>
internal static class Shop_Tokens
{
    private const int TokensPerBooklet = 100;
    private const int BookletsPerMount = 60;

    public static void Draw()
    {
        Spending.Panel("Header", DrawSettings);

        var moons = MoonRegistery.All.Where(x => x.TokenId != null && x.BookletId != null && x.MountId != null).ToList();
        var width = ImGui.GetContentRegionAvail().X;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var perRow = Math.Clamp((int)(width / (230f * ImGuiHelpers.GlobalScale)), 1, moons.Count);
        for (var i = 0; i < moons.Count; i++)
        {
            if (i % perRow != 0)
                ImGui.SameLine();
            var moon = moons[i];
            Spending.Panel($"Mount{moon.TerritoryId}", () => DrawPlanet(moon), (width - spacing * (perRow - 1)) / perRow);
        }
    }

    private static void DrawSettings()
    {
        var columns = ImGui.GetContentRegionAvail().X < 460f * ImGuiHelpers.GlobalScale ? 1 : 2;
        using var table = ImRaii.Table($"##TokenSettings{columns}", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.NoSavedSettings);
        if (!table.Success)
            return;

        ImGui.TableNextColumn();
        Spending.Toggle("Trade tokens for booklets", C.BookletBuy_Enable, x => C.BookletBuy_Enable = x,
            "Leave the mount one off if you only want to turn your tokens into booklets");
        Amount("Go when I have this many tokens", C.BookletBuy_Amount, TokensPerBooklet, x => C.BookletBuy_Amount = x);

        ImGui.TableNextColumn();
        Spending.Toggle("Trade booklets for the mount", C.PlanetMount_Enable, x => C.PlanetMount_Enable = x,
            "The tokens that you have get turned into booklets on this trip too, since the mount needs those");
        Amount("Go when I have this many booklets", C.PlanetMount_Amount, BookletsPerMount, x => C.PlanetMount_Amount = x);
    }

    private static void Amount(string label, int value, int min, Action<int> set)
    {
        ImGui.TextUnformatted(label);
        ImGui.SetNextItemWidth(MathF.Min(140f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        if (ImGui.InputInt($"##{label}", ref value, min, min))
        {
            set(Math.Max(min, value));
            C.SaveDebounced();
        }
    }

    private static void DrawPlanet(CosmicMoonDefinition moon)
    {
        var dim = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
        var normal = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        var mountId = moon.MountId!.Value;
        var unlocked = Spending.Unlocked(mountId) == true;
        PlayerHelper.GetItemCount(moon.TokenId!.Value, out var tokens);
        PlayerHelper.GetItemCount(moon.BookletId!.Value, out var booklets);

        Spending.ItemIcon(mountId);
        ImGui.AlignTextToFramePadding();
        Theme_Colors.HeaderText(moon.DisplayName);
        Spending.TextOnRight(unlocked ? "Unlocked" : "Not unlocked", unlocked ? MissionUi.Green : dim);

        Spending.ItemIcon(moon.BookletId.Value);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Booklets");
        Spending.TextOnRight($"{booklets:N0} / {BookletsPerMount}", normal);
        Spending.Bar(booklets / (float)BookletsPerMount);

        Spending.ItemIcon(moon.TokenId.Value);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Tokens");
        Spending.TextOnRight($"{tokens:N0}", normal);

        // Only full booklets count, but the tokens still get you closer to one
        var left = (BookletsPerMount - booklets) * TokensPerBooklet - tokens;
        using var wrap = ImRaii.TextWrapPos(0f);
        if (!Shop_Cosmocredits.CanBuyAgain(mountId))
            IceGui.Text(dim, "You can only have one of this mount, so it doesn't buy another one");
        else
            IceGui.Text(left > 0 ? dim : MissionUi.Green, left > 0 ? $"{left:N0} more tokens for {(unlocked ? "another one" : "the mount")}" : "You have enough for the mount");
    }
}
