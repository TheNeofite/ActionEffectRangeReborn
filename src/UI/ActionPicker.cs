using ActionEffectRangeReborn.Actions.Data;
using Dalamud.Bindings.ImGui;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ActionEffectRangeReborn.UI;

/// <summary>
/// An action selector that accepts either an action id or (part of) its name.
/// Matching actions are shown as a clickable preview list below the input.
/// </summary>
internal sealed class ActionPicker
{
    private const int MaxMatches = 6;

    private readonly string _id;
    private int _actionId;
    private string _query = string.Empty;
    private List<ActionEntry> _matches = new();

    public ActionPicker(string id) => _id = id;

    /// <summary>The currently selected action id - 0 if nothing was selected.</summary>
    public int ActionId => _actionId;

    public void Draw()
    {
        ImGui.SetNextItemWidth(Theme.Px(220f));
        if (ImGui.InputText($"##{_id}", ref _query, 64))
            Refresh();

        ImGui.SameLine();
        if (_actionId > 0)
        {
            var row = ActionData.GetActionRow((uint)_actionId);
            ImGui.TextDisabled(row.HasValue
                ? $"#{_actionId} {row.Value.Name}"
                : $"#{_actionId}");
        }
        else
        {
            ImGui.TextDisabled("Name or ID");
        }

        if (_matches.Count == 0) return;

        ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
        foreach (var match in _matches)
        {
            var clicked = ImGui.Selectable($"{match.Id}  {match.Name}##{_id}{match.Id}");
            ConfigEditors.HoverPreview(match.Id);
            if (!clicked) continue;

            _actionId = (int)match.Id;
            _query = match.Id.ToString();
            _matches.Clear();
        }
    }

    public void Reset()
    {
        _actionId = 0;
        _query = string.Empty;
        _matches.Clear();
    }

    private void Refresh()
    {
        _matches.Clear();
        _actionId = 0;

        var query = _query.Trim();
        if (query.Length == 0) return;

        // A complete id selects the action directly.
        if (uint.TryParse(query, out var id) && ActionData.GetActionRow(id).HasValue)
            _actionId = (int)id;

        // Numbers match the beginning of an id, everything else matches the name.
        var isNumeric = query.All(c => char.IsDigit(c));
        foreach (var entry in AllActions)
        {
            var hit = isNumeric
                ? entry.Id.ToString().StartsWith(query, StringComparison.Ordinal)
                : entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
            if (!hit) continue;

            _matches.Add(entry);
            if (_matches.Count >= MaxMatches) break;
        }
    }

    private readonly record struct ActionEntry(uint Id, string Name);

    private static List<ActionEntry>? _allActions;

    /// <summary>
    /// All named actions, built once and reused by every picker. The sheet is large (~50k rows),
    /// so the names are converted to strings only once.
    /// </summary>
    private static List<ActionEntry> AllActions
    {
        get
        {
            if (_allActions != null) return _allActions;

            _allActions = new List<ActionEntry>();
            foreach (var row in ActionData.ActionSheet)
            {
                var name = row.Name.ToString();
                if (string.IsNullOrWhiteSpace(name)) continue;
                _allActions.Add(new ActionEntry(row.RowId, name));
            }
            return _allActions;
        }
    }
}
