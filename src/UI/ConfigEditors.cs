using ActionEffectRangeReborn.Actions.Data;
using ActionEffectRangeReborn.Actions.Enums;
using ActionEffectRangeReborn.Drawing;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ActionEffectRangeReborn.UI;

/// <summary>
/// The editors for the per action overrides. Each of them is a separate window that opens
/// on top of the settings window.
/// </summary>
internal static class ConfigEditors
{
    /// <summary>Draws the window frame and the themed background of an editor window.</summary>
    internal static bool BeginEditor(string title, Vector2 size, ref bool open)
    {
        ImGui.SetNextWindowSize(size, ImGuiCond.FirstUseEver);

        // Begin() has to be paired with End() in every case - also when it returns false.
        var visible = ImGui.Begin(title, ref open);
        if (!visible)
        {
            ImGui.End();
            return false;
        }

        try
        {
            Theme.TitleBarAccent();
            return true;
        }
        catch
        {
            // The caller enters its own try/finally only after this method returns true.
            // Close the window here if drawing the title bar itself fails.
            ImGui.End();
            throw;
        }
    }

    /// <summary>
    /// A table with the headers of an overview table. Dispose the returned scope to close it.
    /// </summary>
    /// <remarks>
    /// <c>BeginTable</c> returns <c>false</c> when the table lies outside of the visible area -
    /// then there is no table in ImGui and neither the columns nor the rows may be touched.
    /// <br/><br/>
    /// The scope is used with <c>using</c>, so the table and the pushed style variable are
    /// always closed - even if an exception is thrown while the rows are drawn.
    /// </remarks>
    internal static TableScope BeginTable(string id, params string[] headers)
        => new(id, headers);

    /// <summary>An overview table that closes itself when it is disposed.</summary>
    internal sealed class TableScope : IDisposable
    {
        private readonly bool _active;

        public TableScope(string id, string[] headers)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Theme.Px(Theme.Space.Sm, Theme.Space.Xs));

            _active = ImGui.BeginTable(id, headers.Length,
                ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.RowBg |
                ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp);

            if (_active)
            {
                for (var i = 0; i < headers.Length; i++)
                {
                    // The name column takes the space that is left over, the others stay at their width.
                    var isName = i == 1;
                    ImGui.TableSetupColumn(
                        $"{headers[i]}##col{i}",
                        isName ? ImGuiTableColumnFlags.WidthStretch : ImGuiTableColumnFlags.WidthFixed,
                        isName ? 1f : Theme.Px(i == 0 ? 60f : 100f));
                }
                ImGui.TableHeadersRow();
            }
        }

        /// <summary>Whether the table really exists (it can be completely invisible).</summary>
        public bool Active => _active;

        public void Dispose()
        {
            // "Only call EndTable() if BeginTable() returns true!" - otherwise ImGui would
            // close a table that does not exist.
            if (_active) ImGui.EndTable();

            ImGui.PopStyleVar();
        }
    }

    /// <summary>The hint shown when a list is empty.</summary>
    internal static void EmptyHint(string text)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextFaint))
            ImGui.TextUnformatted(text);
    }

    /// <summary>
    /// Shows a size preview in the game world while the last ImGui item (an action name)
    /// is hovered.
    /// </summary>
    internal static void HoverPreview(uint actionId)
    {
        if (ImGui.IsItemHovered())
            EffectRangeDrawing.SetHoverPreview(actionId);
    }
}

/// <summary>The editor for the list of actions that are never drawn.</summary>
public sealed class ActionBlacklistEditUI
{
    public static ActionBlacklistEditUI Instance { get; } = new();

    private bool _isOpen;
    public bool IsOpen { get => _isOpen; private set => _isOpen = value; }

    public void OpenUI() => _isOpen = true;
    public void CloseUI() => _isOpen = false;

    public void Draw()
    {
        if (!_isOpen) return;

        using var theme = Theme.Apply();

        if (!ConfigEditors.BeginEditor("Action Blacklist", Theme.Px(620, 420), ref _isOpen))
            return;

        // The window has to be closed in every case - also when an exception is thrown while
        // the content is drawn. Otherwise the ImGui window stack gets out of sync.
        try
        {
            Widgets.PageHeader(FontAwesomeIcon.Ban, "Action blacklist",
                "Actions in this list are never drawn.");

            Widgets.GroupLabel("Add an action");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            _picker.Draw();

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
            if (ImGui.Button("Add") && _picker.ActionId > 0)
            {
                if (ActionData.AddToActionBlacklist((uint)_picker.ActionId))
                    _picker.Reset();
            }

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Lg)));

            Widgets.GroupLabel("Blacklisted actions");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            if (Plugin.Config.ActionBlacklist.Length == 0)
            {
                ConfigEditors.EmptyHint("No blacklisted actions.");
            }
            else
            {
                using var table = ConfigEditors.BeginTable("##blacklistTable", "ID", "Name", string.Empty);
                if (table.Active)
                {
                    foreach (var actionId in Plugin.Config.ActionBlacklist)
                    {
                        ImGui.TableNextRow();
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(actionId.ToString());
                        ImGui.TableNextColumn();
                        var row = ActionData.GetActionRow(actionId);
                        ImGui.TextUnformatted(row.HasValue ? row.Value.Name.ToString() : $"Unknown ({actionId})");
                        ConfigEditors.HoverPreview(actionId);
                        ImGui.TableNextColumn();
                        if (ImGui.SmallButton($"Remove##blacklist{actionId}"))
                            ActionData.RemoveFromActionBlacklist(actionId);
                    }
                }
            }
        }
        finally
        {
            ImGui.End();
        }
    }

    private readonly ActionPicker _picker = new("blacklist");
}

/// <summary>The editor for the AoE type and harmfulness overrides.</summary>
public sealed class AoETypeEditUi
{
    public static AoETypeEditUi Instance { get; } = new();

    private bool _isOpen;
    public bool IsOpen { get => _isOpen; private set => _isOpen = value; }

    public void OpenUI() => _isOpen = true;
    public void CloseUI() => _isOpen = false;

    public void Draw()
    {
        if (!_isOpen) return;

        using var theme = Theme.Apply();

        if (!ConfigEditors.BeginEditor("AoE Type Overrides", Theme.Px(700, 460), ref _isOpen))
            return;

        try
        {
            Widgets.PageHeader(FontAwesomeIcon.DrawPolygon, "AoE type overrides",
                "Correct the shape and the harmfulness of an action.");

            Widgets.GroupLabel("Add or change an override");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            _picker.Draw();

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
            ImGui.SetNextItemWidth(Theme.Px(160f));
            ImGui.Combo("##aoeTypeCombo", ref _selectedAoEType, _aoeTypeNames, _aoeTypeNames.Length);

            ImGui.SameLine();
            ImGui.SetNextItemWidth(Theme.Px(130f));
            ImGui.Combo("##harmCombo", ref _selectedHarmfulness, _harmfulnessNames, _harmfulnessNames.Length);

            ImGui.SameLine();
            if (ImGui.Button("Add / Update") && _picker.ActionId > 0)
            {
                ActionData.AddToAoETypeList((uint)_picker.ActionId, (byte)_aoeTypeValues[_selectedAoEType], (ActionHarmfulness)_selectedHarmfulness);
                _picker.Reset();
            }

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Lg)));

            Widgets.GroupLabel("Overrides");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            if (Plugin.Config.AoETypeList.Length == 0)
            {
                ConfigEditors.EmptyHint("No AoE type overrides.");
            }
            else
            {
                using var table = ConfigEditors.BeginTable("##aoeTypeTable", "ID", "Name", "AoE type", "Harmfulness", string.Empty);
                if (table.Active)
                {
                    foreach (var item in Plugin.Config.AoETypeList)
                    {
                        ImGui.TableNextRow();
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(item.ActionId.ToString());
                        ImGui.TableNextColumn();
                        var row = ActionData.GetActionRow(item.ActionId);
                        ImGui.TextUnformatted(row.HasValue ? row.Value.Name.ToString() : $"Unknown ({item.ActionId})");
                        ConfigEditors.HoverPreview(item.ActionId);
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(((ActionAoEType)item.CastType).ToString());
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(item.Harmfulness.ToString());
                        ImGui.TableNextColumn();
                        if (ImGui.SmallButton($"Remove##aoe{item.ActionId}"))
                            ActionData.RemoveFromAoETypeList(item.ActionId);
                    }
                }
            }
        }
        finally
        {
            ImGui.End();
        }
    }

    private readonly ActionPicker _picker = new("aoeType");
    private int _selectedAoEType;
    private int _selectedHarmfulness;

    private readonly ActionAoEType[] _aoeTypeValues = Enum.GetValues<ActionAoEType>();
    private readonly string[] _aoeTypeNames;
    private readonly string[] _harmfulnessNames = Enum.GetNames<ActionHarmfulness>();

    public AoETypeEditUi()
    {
        _aoeTypeNames = _aoeTypeValues.Select(v => v.ToString()).ToArray();
    }
}

/// <summary>The editor for the cone angle overrides.</summary>
public sealed class ConeAoEAngleEditUI
{
    public static ConeAoEAngleEditUI Instance { get; } = new();

    private bool _isOpen;
    public bool IsOpen { get => _isOpen; private set => _isOpen = value; }

    public void OpenUI() => _isOpen = true;
    public void CloseUI() => _isOpen = false;

    public void Draw()
    {
        if (!_isOpen) return;

        using var theme = Theme.Apply();

        if (!ConfigEditors.BeginEditor("Cone Angle Overrides", Theme.Px(700, 460), ref _isOpen))
            return;

        try
        {
            Widgets.PageHeader(FontAwesomeIcon.BezierCurve, "Cone angle overrides",
                "Correct the angle and the rotation of a cone.");

            Widgets.GroupLabel("Add or change an override");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            _picker.Draw();

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
            ImGui.SetNextItemWidth(Theme.Px(150f));
            ImGui.DragFloat("##coneAngle", ref _centralAngleDeg, 1f, 0f, 360f, "%.1f");
            ImGui.SameLine();
            ImGui.TextDisabled("deg");

            ImGui.SameLine();
            ImGui.SetNextItemWidth(Theme.Px(140f));
            ImGui.DragFloat("##coneOffset", ref _rotationOffset, 0.01f, -3.14f, 3.14f, "%.3f");
            ImGui.SameLine();
            ImGui.TextDisabled("rad");

            ImGui.SameLine();
            if (ImGui.Button("Add / Update") && _picker.ActionId > 0)
            {
                ActionData.AddToConeAoEAngleList((uint)_picker.ActionId, _centralAngleDeg / 360f, _rotationOffset);
                _picker.Reset();
                _centralAngleDeg = 45f;
                _rotationOffset = 0f;
            }

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Lg)));

            Widgets.GroupLabel("Overrides");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            if (Plugin.Config.ConeAoeAngleList.Length == 0)
            {
                ConfigEditors.EmptyHint("No cone angle overrides.");
            }
            else
            {
                using var table = ConfigEditors.BeginTable("##coneTable", "ID", "Name", "Angle", "Offset", string.Empty);
                if (table.Active)
                {
                    foreach (var item in Plugin.Config.ConeAoeAngleList)
                    {
                        ImGui.TableNextRow();
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(item.ActionId.ToString());
                        ImGui.TableNextColumn();
                        var row = ActionData.GetActionRow(item.ActionId);
                        ImGui.TextUnformatted(row.HasValue ? row.Value.Name.ToString() : $"Unknown ({item.ActionId})");
                        ConfigEditors.HoverPreview(item.ActionId);
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted($"{item.CentralAngleCycles * 360f:F1}\u00B0");
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted($"{item.RotationOffset:F3}");
                        ImGui.TableNextColumn();
                        if (ImGui.SmallButton($"Remove##cone{item.ActionId}"))
                            ActionData.RemoveFromConeAoEAngleList(item.ActionId);
                    }
                }
            }
        }
        finally
        {
            ImGui.End();
        }
    }

    private readonly ActionPicker _picker = new("coneAngle");
    private float _centralAngleDeg = 45f;
    private float _rotationOffset;
}

/// <summary>
/// The editor for the per action lifetime of a drawn area.
/// </summary>
public sealed class EffectDurationEditUI
{
    public static EffectDurationEditUI Instance { get; } = new();

    private bool _isOpen;
    public bool IsOpen { get => _isOpen; private set => _isOpen = value; }

    public void OpenUI() => _isOpen = true;
    public void CloseUI() => _isOpen = false;

    public void Draw()
    {
        if (!_isOpen) return;

        using var theme = Theme.Apply();

        if (!ConfigEditors.BeginEditor("Effect Duration Overrides", Theme.Px(680, 480), ref _isOpen))
            return;

        try
        {
            Widgets.PageHeader(FontAwesomeIcon.Clock, "Effect duration overrides",
                "How long the drawn area of an action stays visible.");

            Widgets.GroupLabel("Add or change an override");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            _picker.Draw();

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
            ImGui.SetNextItemWidth(Theme.Px(140f));
            ImGui.DragFloat("##durationSeconds", ref _durationSeconds, 0.5f, 0f, 60f, "%.1f");
            ImGui.SameLine();
            ImGui.TextDisabled("sec");

            ImGui.SameLine();
            if (ImGui.Button("Add / Update") && _picker.ActionId > 0)
            {
                ActionData.AddToEffectDurationList((uint)_picker.ActionId, _durationSeconds);
                _picker.Reset();
                _durationSeconds = 5f;
            }

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Sm)));
            using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
                ImGui.TextWrapped("A duration of 0 uses the global \"Persist duration\" from the drawing page.");

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Lg)));

            Widgets.GroupLabel("Overrides");
            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

            if (Plugin.Config.EffectDurationList.Length == 0)
            {
                ConfigEditors.EmptyHint("No effect duration overrides.");
            }
            else
            {
                using var table = ConfigEditors.BeginTable("##durationTable", "ID", "Name", "Duration", string.Empty);
                if (table.Active)
                {
                    foreach (var item in Plugin.Config.EffectDurationList)
                    {
                        ImGui.TableNextRow();
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(item.ActionId.ToString());
                        ImGui.TableNextColumn();
                        var row = ActionData.GetActionRow(item.ActionId);
                        ImGui.TextUnformatted(row.HasValue ? row.Value.Name.ToString() : $"Unknown ({item.ActionId})");
                        ConfigEditors.HoverPreview(item.ActionId);
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(item.Seconds > 0f ? $"{item.Seconds:F1} s" : "global");
                        ImGui.TableNextColumn();
                        if (ImGui.SmallButton($"Remove##duration{item.ActionId}"))
                            ActionData.RemoveFromEffectDurationList(item.ActionId);
                    }
                }
            }

            ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Lg)));

            // The predefined durations (they can be overridden with an entry of 0).
            using var predefined = Widgets.CollapsibleCard(
                "predefinedDurations", FontAwesomeIcon.Clock, "Predefined durations");
            if (predefined.Open)
            {
                using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
                    ImGui.TextWrapped("Override them by adding an entry for the action id.");
                ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));

                using var table = ConfigEditors.BeginTable(
                    "##predefinedDurationTable", "ID", "Name", "Duration");
                if (table.Active)
                {
                    foreach (var (actionId, seconds) in ActionData.GetPredefinedEffectDurations())
                    {
                        ImGui.TableNextRow();
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(actionId.ToString());
                        ImGui.TableNextColumn();
                        var row = ActionData.GetActionRow(actionId);
                        ImGui.TextUnformatted(row.HasValue ? row.Value.Name.ToString() : $"Unknown ({actionId})");
                        ConfigEditors.HoverPreview(actionId);
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted($"{seconds:F1} s");
                    }
                }
            }
        }
        finally
        {
            ImGui.End();
        }
    }

    private readonly ActionPicker _picker = new("effectDuration");
    private float _durationSeconds = 5f;
}
