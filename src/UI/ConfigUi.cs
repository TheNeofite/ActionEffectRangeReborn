using ActionEffectRangeReborn.Actions.Data;
using ActionEffectRangeReborn.Actions.Enums;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace ActionEffectRangeReborn.UI;

/// <summary>
/// The plugin's settings window: a sidebar with the categories on the left and the settings
/// of the selected category on the right.
/// </summary>
public static class ConfigUi
{
    /// <summary>The categories the settings are split into.</summary>
    private enum ConfigPage
    {
        Drawing,
        Filters,
        Overrides,
        Debug,
        Info,
    }

    /// <summary>
    /// Last saved state of the configuration. It is used to detect changes and to save the
    /// configuration immediately - there is no need to press "Save & Close".
    /// </summary>
    private static string? _lastConfigSnapshot;

    /// <summary>
    /// The configuration is only compared every 250 ms - serializing it on every frame would
    /// be needless overhead.
    /// </summary>
    private static long _nextSnapshotCheck;

    private static ConfigPage _page = ConfigPage.Drawing;

    /// <summary>Opens or closes the settings through one of the slash commands.</summary>
    public static void Toggle()
    {
        if (Plugin.InConfig)
            Close();
        else
            Plugin.InConfig = true;
    }

    /// <summary>Closes the settings and all editors and persists the latest changes.</summary>
    private static void Close()
    {
        Plugin.InConfig = false;
        CloseSubUIs();
        SaveIfChanged(force: true);
    }

    public static void Draw()
    {
        if (!Plugin.InConfig) return;

        // The theme is pushed for the whole window, so every widget in it uses the palette.
        using var theme = Theme.Apply();

        ImGui.SetNextWindowSize(Theme.Px(880, 620), ImGuiCond.FirstUseEver);

        // The title bar has the usual buttons: "-" collapses the window, "x" closes it.
        // The settings are saved as soon as something changes, so closing is enough.
        var open = Plugin.InConfig;
        var begun = false;

        try
        {
            // The flag is set right after Begin(), no matter what it returns: a Begin() that
            // returns false still sits on the ImGui window stack and needs its End().
            var visible = ImGui.Begin("ActionEffectRangeReborn", ref open);
            begun = true;

            if (visible)
            {
                Theme.TitleBarAccent();

                DrawLayout();

                SaveIfChanged();
            }
        }
        finally
        {
            if (begun) ImGui.End();
        }

        if (!open)
        {
            // Closed via the title bar or the "Close" button.
            Close();
        }

        // Draw editor windows (must be outside main window Begin/End)
        ActionBlacklistEditUI.Instance.Draw();
        AoETypeEditUi.Instance.Draw();
        ConeAoEAngleEditUI.Instance.Draw();
        EffectDurationEditUI.Instance.Draw();
    }

    /// <summary>
    /// The window body: the sidebar on the left, the page on the right.
    /// </summary>
    private static void DrawLayout()
    {
        var sidebarWidth = Theme.Px(190f);
        var region = ImGui.GetContentRegionAvail();

        // The panel of the sidebar is drawn on the window behind it, so that its rounded
        // corners are not cut off by the child window's clip rectangle.
        var panelMin = ImGui.GetCursorScreenPos();
        var panelMax = panelMin + new Vector2(sidebarWidth, region.Y);
        var rounding = Theme.Px(Theme.Radius.Md);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(panelMin, panelMax, Theme.U32(Theme.Sidebar), rounding);
        draw.AddRect(panelMin, panelMax, Theme.U32(Theme.Border), rounding, ImDrawFlags.None, Theme.Px(1f));

        // The sidebar is drawn in its own child, so the page next to it can scroll on its own.
        using (Theme.PushPadding(Theme.Space.Sm))
        {
            ImGui.BeginChild("###sidebar", new Vector2(sidebarWidth, region.Y), false,
                ImGuiWindowFlags.AlwaysUseWindowPadding);
            try
            {
                DrawSidebar();
            }
            finally
            {
                ImGui.EndChild();
            }
        }

        ImGui.SameLine(0, Theme.Px(Theme.Space.Md));

        using (Theme.PushPadding(Theme.Space.Lg))
        {
            ImGui.BeginChild("###content", new Vector2(0, region.Y), false,
                ImGuiWindowFlags.AlwaysUseWindowPadding);
            try
            {
                DrawPage();
            }
            finally
            {
                ImGui.EndChild();
            }
        }
    }

    /// <summary>The category list on the left.</summary>
    private static void DrawSidebar()
    {
        // The plugin icon replaces the text title, like in the Puni.sh plugins.
        ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Sm)));
        DrawSidebarIcon();
        ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Sm)));
        Theme.GradientDivider();

        // The navigation rows use the whole width of the sidebar, so they line up with the
        // padding of the panel.
        var navWidth = ImGui.GetContentRegionAvail().X;

        foreach (var (page, icon, label) in NavEntries())
        {
            if (Widgets.NavItem($"###nav{page}", icon, label, _page == page, navWidth))
                _page = page;
        }

        // Theme controls live directly in the sidebar; there is no separate appearance page.
        // Keep them at the bottom when the window is tall enough, but let them follow the
        // navigation naturally in a small window instead of leaving the visible area.
        var bottomMargin = Theme.Px(Theme.Space.Lg);
        var footerHeight = Theme.Px(14f) + Theme.NavRowHeight
            + Theme.Px(Theme.Space.Md + Theme.Space.Sm) + bottomMargin;
        var footerSpace = ImGui.GetContentRegionAvail().Y - footerHeight;
        ImGui.Dummy(new Vector2(0, MathF.Max(Theme.Px(Theme.Space.Md), footerSpace)));

        DrawAccentSwatches();
        ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Sm)));

        var lightMode = Plugin.Config.LightMode;
        if (Widgets.NavItem("###lightTheme", lightMode ? FontAwesomeIcon.Moon : FontAwesomeIcon.Sun,
                lightMode ? "Dark Theme" : "Light Theme", lightMode, navWidth))
        {
            Plugin.Config.LightMode = !lightMode;
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Switch between the dark and light interface.");
    }

    /// <summary>Draws the plugin icon centred at the top of the sidebar.</summary>
    private static void DrawSidebarIcon()
    {
        var availableWidth = ImGui.GetContentRegionAvail().X;
        var size = MathF.Min(Theme.Px(96f), availableWidth);
        var iconPath = Path.Combine(
            Plugin.PluginInterface.AssemblyLocation.DirectoryName!, "images", "icon.png");

        // Reserve and draw at the same centred position, so the icon does not jump sideways
        // when its asynchronous load completes.
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, (availableWidth - size) / 2f));

        // GetFromFile returns a shared texture. TryGetWrap keeps it valid for this frame;
        // until the asynchronous load has finished we only reserve the same amount of space.
        if (File.Exists(iconPath) && Plugin.TextureProvider.GetFromFileAbsolute(iconPath)
                .TryGetWrap(out var texture, out _))
        {
            ImGui.Image(texture.Handle, new Vector2(size));
        }
        else
        {
            ImGui.Dummy(new Vector2(size));
        }
    }

    /// <summary>The categories, with their icon and label.</summary>
    private static IEnumerable<(ConfigPage, FontAwesomeIcon, string)> NavEntries()
    {
        yield return (ConfigPage.Drawing, FontAwesomeIcon.Shapes, "Drawing");
        yield return (ConfigPage.Filters, FontAwesomeIcon.Filter, "Filters");
        yield return (ConfigPage.Overrides, FontAwesomeIcon.SlidersH, "Overrides");
        yield return (ConfigPage.Debug, FontAwesomeIcon.Bug, "Debug");
        yield return (ConfigPage.Info, FontAwesomeIcon.InfoCircle, "Info");
    }

    /// <summary>A row of preset accent colours; clicking one recolours the whole interface.</summary>
    private static void DrawAccentSwatches()
    {
        var size = Theme.Px(14f);
        var gap = Theme.Px(Theme.Space.Xs);
        var total = Theme.AccentPresets.Length * size + (Theme.AccentPresets.Length - 1) * gap;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, (ImGui.GetContentRegionAvail().X - total) / 2f));

        var dl = ImGui.GetWindowDrawList();
        for (var i = 0; i < Theme.AccentPresets.Length; i++)
        {
            var colour = Theme.AccentPresets[i];
            var pos = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton($"###accent{i}", new Vector2(size, size)))
                Plugin.Config.AccentColor = colour;

            var selected = Theme.SameColour(Plugin.Config.AccentColor, colour);
            var c = ImGui.IsItemHovered() ? Vector4.Lerp(colour, Vector4.One, 0.17f) : colour;
            dl.AddCircleFilled(pos + new Vector2(size / 2f), size / 2f, Theme.U32(c));
            if (selected)
                dl.AddCircle(pos + new Vector2(size / 2f), size / 2f + Theme.Px(2f), Theme.U32(Theme.Text), 0, Theme.Px(1.5f));

            if (i < Theme.AccentPresets.Length - 1) ImGui.SameLine(0, gap);
        }
    }

    /// <summary>The page of the currently selected category.</summary>
    private static void DrawPage()
    {
        switch (_page)
        {
            case ConfigPage.Info:
                DrawInfoPage();
                break;
            case ConfigPage.Drawing:
                DrawDrawingPage();
                break;
            case ConfigPage.Filters:
                DrawFiltersPage();
                break;
            case ConfigPage.Overrides:
                DrawOverridesPage();
                break;
            case ConfigPage.Debug:
                DrawDebugPage();
                break;
        }
    }

    // ================================================================================================
    // Info
    // ================================================================================================

    private static void DrawInfoPage()
    {
        Widgets.PageHeader(FontAwesomeIcon.InfoCircle, "Info",
            "Version, author and a short description of the plugin.");

        using (Widgets.Card("generalInfo"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.InfoCircle, "About");

            using (Widgets.BeginSettingsTable("##generalInfoTable"))
            {
                Widgets.ValueRow("Version", Plugin.PluginInterface.Assembly.GetName().Version?.ToString(3) ?? "1.0.0");
                Widgets.ValueRow("Dalamud API", "15");
                Widgets.ValueRow("Author", "Neofite");
            }

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
            using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
            {
                ImGui.TextWrapped(
                    "The plugin shows the area of effect of the action you use directly in the game world. " +
                    "All settings are applied and saved immediately.");
            }
        }
    }

    // ================================================================================================
    // Drawing
    // ================================================================================================

    private static void DrawDrawingPage()
    {
        Widgets.PageHeader(FontAwesomeIcon.Shapes, "Drawing",
            "What is drawn, in which colour, and how long it stays visible.");

        using (Widgets.Card("drawTypes"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.Tint, "Types of effect");

            using (Widgets.BeginSettingsTable("##drawTypesTable"))
            {
                Widgets.ToggleRow("Harmful actions", "Draw attack and debuff ranges (red).",
                    ref Plugin.Config.DrawHarmful);
                Widgets.ToggleRow("Beneficial actions", "Draw healing and buff ranges (green).",
                    ref Plugin.Config.DrawBeneficial);
            }

            if (Plugin.Config.DrawHarmful || Plugin.Config.DrawBeneficial)
            {
                ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

                // The colour editor needs a wide column: ImGui divides the width between the
                // colour button and the four number fields (R, G, B, A). With less than
                // ~220 px the numbers are squeezed into each other.
                using (Widgets.BeginSettingsTable("##drawColoursTable", 240))
                {
                    if (Plugin.Config.DrawHarmful)
                        Widgets.Row("Harmful colour", "The colour of attack and debuff ranges.",
                            () => ImGui.ColorEdit4("##harmfulColour", ref Plugin.Config.HarmfulColour), 240);
                    if (Plugin.Config.DrawBeneficial)
                        Widgets.Row("Beneficial colour", "The colour of healing and buff ranges.",
                            () => ImGui.ColorEdit4("##beneficialColour", ref Plugin.Config.BeneficialColour), 240);
                }
            }
        }

        using (Widgets.Card("drawShape"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.DrawPolygon, "Shape rendering");

            // The control column is wide enough for the longest option of the combo below
            // ("Draw outline (outer ring) only").
            using (Widgets.BeginSettingsTable("##drawShapeTable", 210))
            {
                Widgets.Row("Large circle handling", "What to do with very large circular ranges.",
                    () => ImGui.Combo("##largeOpt", ref Plugin.Config.LargeDrawOpt, Configuration.LargeDrawOptions),
                    210);
                if (Plugin.Config.LargeDrawOpt != 1)
                    Widgets.Row("Large circle threshold", "Circular ranges larger than this (in yalms) count as large.",
                        () => ImGui.DragInt("##largeThreshold", ref Plugin.Config.LargeThreshold, 1, 1, 100),
                        100);
                Widgets.ToggleRow("Outer ring", "Draw the outline of the area.",
                    ref Plugin.Config.OuterRing);
                Widgets.ToggleRow("Preview on hover", "Show the size of an action in the game world while hovering it on the hotbar or in an override editor.",
                    ref Plugin.Config.PreviewOnHover);
                Widgets.Row("Ring thickness", "The thickness of the outline, in pixels.",
                    () => ImGui.DragInt("##thickness", ref Plugin.Config.Thickness, 1, 1, 10), 100);
                Widgets.ToggleRow("Fill shapes", "Fill the area with colour.",
                    ref Plugin.Config.Filled);
                if (Plugin.Config.Filled)
                    Widgets.Row("Fill transparency", "0 is invisible, 1 is fully opaque.",
                        () => ImGui.DragFloat("##fillAlpha", ref Plugin.Config.FillAlpha, 0.01f, 0f, 1f, "%.2f"), 100);
                Widgets.Row("Circle segments", "How round the circles and cones are. More is smoother.",
                    () => ImGui.DragInt("##segments", ref Plugin.Config.NumSegments, 1, 16, 360), 100);
            }
        }

        using (Widgets.Card("drawTiming"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.Clock, "Timing");

            using (Widgets.BeginSettingsTable("##drawTimingTable"))
            {
                Widgets.Row("Draw delay", "How long to wait before the area appears (seconds).",
                    () => ImGui.DragFloat("##drawDelay", ref Plugin.Config.DrawDelay, 0.05f, 0f, 5f, "%.2f"), 100);
                Widgets.Row("Persist duration", "How long the area stays visible (seconds).",
                    () => ImGui.DragFloat("##persist", ref Plugin.Config.PersistSeconds, 0.1f, 0.1f, 30f, "%.1f"), 100);
            }

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
            using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
            {
                ImGui.TextWrapped(
                    "The duration can be set per action under \"Overrides\" - the duration here is the " +
                    "default for every action without its own value.");
            }
        }
    }

    // ================================================================================================
    // Filters
    // ================================================================================================

    private static void DrawFiltersPage()
    {
        Widgets.PageHeader(FontAwesomeIcon.Filter, "Filters",
            "Which kinds of actions are drawn at all.");

        using (Widgets.Card("filters"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.ListUl, "Action categories");

            using (Widgets.BeginSettingsTable("##filtersTable"))
            {
                Widgets.ToggleRow("Ground-targeted actions", "Draw for ground-targeted AoEs (the target position on the ground).",
                    ref Plugin.Config.DrawGT);
                Widgets.ToggleRow("Special / Artillery actions", "Draw for actions of the special and artillery categories.",
                    ref Plugin.Config.DrawEx);
            }
        }

        using (Widgets.Card("filtersZones"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.Globe, "Zones");

            using (Widgets.BeginSettingsTable("##filtersZonesTable"))
            {
                Widgets.ToggleRow("Enable in PvP zones", "Also draw in PvP. The action data can differ there.",
                    ref Plugin.Config.EnabledPvP);
            }
        }

        using (Widgets.Card("filtersPets"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.Cubes, "Summons and pets");

            using (Widgets.BeginSettingsTable("##filtersPetsTable"))
            {
                Widgets.ToggleRow("ACN / SMN / SCH pets", "Draw for Carbuncle, Bahamut, Phoenix and the like.",
                    ref Plugin.Config.DrawACNPets);
                Widgets.ToggleRow("Other summoned companions", "Draw for summoned entities from jobs other than ACN, SMN and SCH.",
                    ref Plugin.Config.DrawSummonedCompanions);
            }
        }

        using (Widgets.Card("filtersCasting"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.Magic, "Casting preview");

            using (Widgets.BeginSettingsTable("##filtersCastingTable"))
            {
                Widgets.ToggleRow("Draw while casting", "Show the area of effect already while the action is being cast.",
                    ref Plugin.Config.DrawWhenCasting);
                if (Plugin.Config.DrawWhenCasting)
                {
                    Widgets.ToggleRow("Until the cast ends", "Keep the preview visible until the cast finishes or is cancelled.",
                        ref Plugin.Config.DrawWhenCastingUntilCastEnd);
                }
            }

            if (Plugin.Config.DrawWhenCasting)
            {
                // The colour editor gets its own wide table - see the drawing page.
                using (Widgets.BeginSettingsTable("##castingColourTable", 240))
                {
                    Widgets.Row("Casting colour", "The colour of the preview during the cast.",
                        () => ImGui.ColorEdit4("##castingColour", ref Plugin.Config.DrawWhenCastingColour), 240);
                }
            }
        }
    }

    // ================================================================================================
    // Overrides
    // ================================================================================================

    private static void DrawOverridesPage()
    {
        Widgets.PageHeader(FontAwesomeIcon.SlidersH, "Overrides",
            "Adjust individual actions - hide them, change their shape or their duration.");

        using (Widgets.Card("overrides"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.Wrench, "Action specific settings");

            using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
            {
                ImGui.TextWrapped(
                    "These lists let you correct actions whose data in the game does not match what " +
                    "actually happens - for example an action that is a cone but is listed as a circle.");
            }
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            using (Widgets.BeginSettingsTable("##overridesTable"))
            {
                Widgets.Row("Action blacklist",
                    $"Actions that are never drawn. ({Plugin.Config.ActionBlacklist.Length} entries)",
                    () =>
                    {
                        if (ImGui.Button("Open##blacklist"))
                            ActionBlacklistEditUI.Instance.OpenUI();
                    }, 100);
                Widgets.Row("AoE type overrides",
                    $"Change the shape and harmfulness of an action. ({Plugin.Config.AoETypeList.Length} entries)",
                    () =>
                    {
                        if (ImGui.Button("Open##aoetype"))
                            AoETypeEditUi.Instance.OpenUI();
                    }, 100);
                Widgets.Row("Cone angle overrides",
                    $"Change the angle and the rotation of a cone. ({Plugin.Config.ConeAoeAngleList.Length} entries)",
                    () =>
                    {
                        if (ImGui.Button("Open##coneangle"))
                            ConeAoEAngleEditUI.Instance.OpenUI();
                    }, 100);
                Widgets.Row("Effect duration overrides",
                    $"How long a drawn area stays visible. ({Plugin.Config.EffectDurationList.Length} entries)",
                    () =>
                    {
                        if (ImGui.Button("Open##effectduration"))
                            EffectDurationEditUI.Instance.OpenUI();
                    }, 100);
            }
        }

        // A short overview of what is currently overridden, so the user does not have to open
        // every editor to see what is in there.
        if (Plugin.Config.ActionBlacklist.Length + Plugin.Config.AoETypeList.Length
            + Plugin.Config.ConeAoeAngleList.Length + Plugin.Config.EffectDurationList.Length > 0)
        {
            using (Widgets.Card("overridesSummary"))
            {
                Widgets.SectionHeader(FontAwesomeIcon.ListUl, "Current overrides");

                using (Widgets.BeginSettingsTable("##overridesSummaryTable"))
                {
                    foreach (var actionId in Plugin.Config.ActionBlacklist)
                        Widgets.ValueRow("Blacklisted", DescribeAction(actionId));
                    foreach (var item in Plugin.Config.AoETypeList)
                        Widgets.ValueRow("AoE type", $"{DescribeAction(item.ActionId)} -> {(ActionAoEType)item.CastType}, {item.Harmfulness}");
                    foreach (var item in Plugin.Config.ConeAoeAngleList)
                        Widgets.ValueRow("Cone angle", $"{DescribeAction(item.ActionId)} -> {item.CentralAngleCycles * 360f:F1}°, offset {item.RotationOffset:F3}");
                    foreach (var item in Plugin.Config.EffectDurationList)
                        Widgets.ValueRow("Duration", $"{DescribeAction(item.ActionId)} -> {(item.Seconds > 0f ? $"{item.Seconds:F1}s" : "global")}");
                }
            }
        }
    }

    /// <summary>The name and id of an action, for the override overview.</summary>
    private static string DescribeAction(uint actionId)
    {
        var row = ActionData.GetActionRow(actionId);
        var name = row.HasValue ? row.Value.Name.ToString() : "Unknown";
        return $"{name} ({actionId})";
    }

    // ================================================================================================
    // Debug
    // ================================================================================================

    private static void DrawDebugPage()
    {
        Widgets.PageHeader(FontAwesomeIcon.Bug, "Debug",
            "Logging for when something does not look right.");

        using (Widgets.Card("debug"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.Terminal, "Log output");

            using (Widgets.BeginSettingsTable("##debugTable"))
            {
                Widgets.ToggleRow("Log debug info", "Write debug information to the Dalamud log.",
                    ref Plugin.Config.LogDebug);
                Widgets.ToggleRow("Verbose AoE debug",
                    "Very chatty output: every action effect, snapshot and drawing queue entry. " +
                    "Only enable it when you need to analyse a problem - it fills the log quickly.",
                    ref Plugin.Config.VerboseDebug);
            }
        }

        using (Widgets.Card("debugHint"))
        {
            Widgets.SectionHeader(FontAwesomeIcon.InfoCircle, "Where to find the log");

            using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
            {
                ImGui.TextWrapped(
                    "The Dalamud log is in the folder XIVLauncher in your Dalamud configuration. " +
                    "Entries of this plugin are marked with \"[ActionEffectRangeReborn]\".");
            }
        }
    }

    // ================================================================================================
    // Saving
    // ================================================================================================

    /// <summary>
    /// Saves the configuration as soon as something changed, so the settings are applied and
    /// persisted without pressing "Save & Close".
    /// </summary>
    private static void SaveIfChanged(bool force = false)
    {
        if (!force)
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (now < _nextSnapshotCheck) return;
            _nextSnapshotCheck = now + System.Diagnostics.Stopwatch.Frequency / 4;
        }

        string snapshot;
        try
        {
            snapshot = JsonConvert.SerializeObject(Plugin.Config);
        }
        catch (Exception)
        {
            // Should never happen - if it does, the config is simply not saved automatically.
            return;
        }

        if (!force && string.Equals(_lastConfigSnapshot, snapshot, StringComparison.Ordinal)) return;

        try
        {
            Plugin.Config.Save();
            // Only remember the snapshot after a successful save; otherwise a failed write
            // would suppress every later automatic retry.
            _lastConfigSnapshot = snapshot;
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "Failed to save the plugin configuration");
        }
    }

    private static void CloseSubUIs()
    {
        ActionBlacklistEditUI.Instance.CloseUI();
        AoETypeEditUi.Instance.CloseUI();
        ConeAoEAngleEditUI.Instance.CloseUI();
        EffectDurationEditUI.Instance.CloseUI();
    }
}
