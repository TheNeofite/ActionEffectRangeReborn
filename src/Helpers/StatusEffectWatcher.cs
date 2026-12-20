using Dalamud.Game.ClientState.Objects.Types;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;

namespace ActionEffectRangeReborn.Helpers;

/// <summary>
/// Watches the status effects of the local player.
/// </summary>
/// <remarks>
/// Long lasting ground effects (Asylum, Liturgy of the Bell, Salted Earth, ...) put a status
/// effect on the caster. The status disappears as soon as the effect ends - which happens
/// earlier than the duration from the action sheet when the effect is replaced or the caster
/// dies. Watching the status therefore tells us exactly when the drawn area has to disappear.
/// </remarks>
internal static class StatusEffectWatcher
{
    /// <summary>
    /// All status ids of the game, grouped by their (untranslated) sheet name.
    /// Built lazily on first use - the status sheet has ~5800 rows, so it is only read once.
    /// </summary>
    private static Dictionary<string, uint[]>? _statusIdsByName;

    private static readonly Dictionary<string, uint[]> _resolvedIds = new();

    /// <summary>
    /// Status ids that were verified against the status sheet of the game. They are used as a
    /// fallback for the name lookup, because the names in the sheet are localised - the english
    /// name of a status is not always the one the client shows.
    /// </summary>
    private static readonly Dictionary<string, uint[]> KnownStatusIds = new(StringComparer.OrdinalIgnoreCase)
    {
        // Asylum (WHM) - the effect itself and the "Enhanced Asylum" trait variant.
        { "Asylum", new uint[] { 739, 1911, 1912 } },
        // Salted Earth (DRK) - the patch and the mitigation variant.
        { "Salted Earth", new uint[] { 749, 3036, 3037 } },
        // Liturgy of the Bell (WHM) - 5 stacks on the caster.
        { "Liturgy of the Bell", new uint[] { 2709 } },
        // Macrocosmos (AST).
        { "Macrocosmos", new uint[] { 2718, 3104, 3989 } },
        // Doton (NIN).
        { "Doton", new uint[] { 501, 3187, 4304 } },
    };

    /// <summary>
    /// Resolves all status ids that belong to the given status name.
    /// </summary>
    /// <remarks>
    /// The names are the raw (english) names of the status sheet, so the lookup works
    /// independently of the client language. Some names exist multiple times (e.g. "Asylum"
    /// has a row for the effect itself and one for the "Enhanced Asylum" trait) - all of them
    /// are returned, the area ends when none of them is active anymore.
    /// </remarks>
    public static uint[] ResolveStatusIds(string statusName)
    {
        if (_resolvedIds.TryGetValue(statusName, out var cached)) return cached;

        // Start with the verified ids - they work even when the sheet is localised.
        var result = new List<uint>();
        if (KnownStatusIds.TryGetValue(statusName, out var known))
            result.AddRange(known);

        foreach (var id in ResolveIdsByName(statusName))
        {
            if (!result.Contains(id)) result.Add(id);
        }

        var ids = result.ToArray();
        _resolvedIds[statusName] = ids;
        return ids;
    }

    /// <summary>
    /// Looks the status ids of a name up in the status sheet.
    /// </summary>
    private static uint[] ResolveIdsByName(string statusName)
    {
        if (_statusIdsByName == null)
        {
            _statusIdsByName = new Dictionary<string, uint[]>(StringComparer.OrdinalIgnoreCase);

            var sheet = Plugin.DataManager.Excel.GetSheet<Status>();
            var grouped = new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);

            foreach (var row in sheet)
            {
                var name = row.Name.ToString();
                if (string.IsNullOrEmpty(name)) continue;

                if (!grouped.TryGetValue(name, out var ids))
                {
                    ids = new List<uint>();
                    grouped[name] = ids;
                }

                ids.Add(row.RowId);
            }

            foreach (var (name, ids) in grouped)
                _statusIdsByName[name] = ids.ToArray();
        }

        return _statusIdsByName.TryGetValue(statusName, out var found) ? found : Array.Empty<uint>();
    }

    /// <summary>
    /// Checks whether the local player currently has one of the given status effects.
    /// </summary>
    public static bool HasStatus(uint[] statusIds)
    {
        if (statusIds == null || statusIds.Length == 0) return false;

        var player = Plugin.ObjectTable.LocalPlayer as IBattleChara;
        if (player == null) return false;

        foreach (var status in player.StatusList)
        {
            foreach (var id in statusIds)
            {
                if (status.StatusId == id) return true;
            }
        }

        return false;
    }
}
