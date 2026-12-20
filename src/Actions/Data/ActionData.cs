using ActionEffectRangeReborn.Actions.Enums;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using XLAction = Lumina.Excel.Sheets.Action;
using LocalActionCategory = ActionEffectRangeReborn.Actions.Enums.ActionCategory;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace ActionEffectRangeReborn.Actions.Data;

public static class ActionData
{
    #region Excel Sheets

    // Generated sheets - OFFICIAL API, use for everything possible
    private static ExcelSheet<XLAction>? _actionSheet;

    internal static ExcelSheet<XLAction> ActionSheet => _actionSheet ??= Plugin.DataManager.Excel.GetSheet<XLAction>();

    // RawRow fallback ONLY for Unknown46 (not exposed in generated sheet)
    private static ExcelSheet<RawRow>? _actionSheetRaw;
    internal static ExcelSheet<RawRow> ActionSheetRaw => _actionSheetRaw ??= Plugin.DataManager.Excel.GetSheet<RawRow>((Lumina.Data.Language?)Plugin.DataManager.Language, "Action");

    /// <summary>
    /// Column index of Action.Unknown46 in the raw sheet.
    /// </summary>
    /// <remarks>
    /// The generated sheet does not expose Unknown46 any more, so it is read from the raw row.
    /// The index was verified against the ground truth of the original plugin:
    /// Salted Earth / Doton = 2, Celestial Opposition = 1, Fire = 1, Cure = 2.
    /// (Column 45 - which was used before - holds a completely different field and produced
    /// values of 0/4/7, which made the harmfulness detection unreliable.)
    /// </remarks>
    private const int Unknown46Column = 47;

    #endregion

    #region Customisation Data Containers

    private static readonly ActionBlacklist actionBlacklist = new(Plugin.Config);
    private static readonly AoETypeOverridingList aoeTypeOverridingList = new(Plugin.Config);
    private static readonly ConeAoEAngleOverridingList coneAoEAngleOverridingList = new(Plugin.Config);
    private static readonly EffectDurationList effectDurationList = new(Plugin.Config);

    public static void ReloadCustomisedData()
    {
        actionBlacklist.Reload();
        aoeTypeOverridingList.Reload();
        coneAoEAngleOverridingList.Reload();
        effectDurationList.Reload();
    }

    public static void SaveCustomisedData(bool writeToFile = false)
    {
        actionBlacklist.Save(writeToFile);
        aoeTypeOverridingList.Save(writeToFile);
        coneAoEAngleOverridingList.Save(writeToFile);
        effectDurationList.Save(writeToFile);
    }

    #endregion

    #region Action Data Queries - Generated Sheets for most, RawRow for Unknown46

    /// <summary>
    /// Gets the action row from GENERATED SHEET (typsafe, proper FK navigation)
    /// </summary>
    public static XLAction? GetActionRow(uint actionId)
        => ActionSheet.GetRowOrDefault(actionId);

    /// <summary>
    /// Checks if action is player-usable using GENERATED SHEET FK navigation
    /// </summary>
    public static bool IsPlayerTriggeredAction(XLAction? actionRow)
    {
        if (!actionRow.HasValue) return false;

        // Generated sheet FK navigation: .ClassJobCategory -> RowRef<XLClassJobCategory>
        var classJobCat = actionRow.Value.ClassJobCategory;
        bool hasClassJob = classJobCat.IsValid && classJobCat.Value.RowId > 0;

        // IsPvP from generated sheet (bool property)
        bool isPvP = actionRow.Value.IsPvP;

        return hasClassJob || isPvP;
    }

    /// <summary>
    /// Gets action category using GENERATED SHEET FK navigation (RELIABLE)
    /// </summary>
    public static LocalActionCategory GetActionCategory(XLAction? actionRow)
    {
        if (!actionRow.HasValue) return LocalActionCategory.Invalid;

        // Generated sheet FK: .ActionCategory -> RowRef<XLActionCategory>
        // The RowId of the category IS the enum value (1=Spell, 2=Ability, 3=WS, etc.)
        var catRef = actionRow.Value.ActionCategory;
        if (catRef.IsValid)
        {
            var categoryId = (uint)catRef.Value.RowId;
            return (LocalActionCategory)categoryId;
        }

        return LocalActionCategory.Invalid;
    }

    /// <summary>
    /// Gets action category by ID - uses generated sheet
    /// </summary>
    public static LocalActionCategory GetActionCategory(uint actionId)
    {
        var row = GetActionRow(actionId);
        return row.HasValue ? GetActionCategory(row) : LocalActionCategory.Invalid;
    }

    public static bool IsCombatActionCategory(LocalActionCategory actionCategory)
        => actionCategory is LocalActionCategory.Spell
            or LocalActionCategory.Weaponskill
            or LocalActionCategory.Ability
            or LocalActionCategory.LimitBreak
            or LocalActionCategory.LimitBreakAlt;

    public static bool IsSpecialOrArtilleryActionCategory(LocalActionCategory actionCategory)
        => actionCategory is LocalActionCategory.Special or LocalActionCategory.Artillery;

    /// <summary>
    /// Base harmfulness of an action, read from Action.Unknown46.
    /// 1 = harmful, 2 = beneficial, 0 = no direct effect (summons, movement, buffs without
    /// a hitbox). The values are verified against the raw sheet - see Unknown46Column.
    /// </summary>
    /// <remarks>
    /// The sheet is wrong for a few actions (e.g. all grounded attacking AoEs have 2) - those
    /// are corrected by the HarmfulnessMap.
    /// </remarks>
    public static ActionHarmfulness GetActionHarmfulness(uint actionId)
    {
        var raw = ActionSheetRaw.GetRowOrDefault(actionId);
        if (!raw.HasValue) return ActionHarmfulness.None;

        return raw.Value.ReadUInt8Column(Unknown46Column) switch
        {
            1 => ActionHarmfulness.Harmful,
            2 => ActionHarmfulness.Beneficial,
            _ => ActionHarmfulness.None
        };
    }

    #endregion

    #region Customisation Data Access

    public static bool IsActionBlacklisted(uint actionId)
        => actionBlacklist.Contains(actionId);

    public static bool TryGetModifiedAoEType(uint actionId, out AoETypeDataItem? item)
        => aoeTypeOverridingList.TryGet(actionId, out item);

    /// <summary>
    /// Correction layer for the harmfulness of actions whose Unknown46 value is wrong.
    /// </summary>
    public static bool TryGetHarmfulness(uint actionId, out ActionHarmfulness harmfulness)
        => HarmfulnessMap.Predefined.TryGetValue(actionId, out harmfulness);

    public static bool TryGetModifiedCone(uint actionId, out ConeAoEAngleDataItem? item)
        => coneAoEAngleOverridingList.TryGet(actionId, out item);

    public static bool TryGetConeAoEDefaultAngle(byte effectRange, out float angle)
        => ConeAoEAngleMap.DefaultAnglesByRange.TryGetValue(effectRange, out angle);

    /// <summary>
    /// Some actions have a placeholder effect range in the action sheet and store the real
    /// value in another action (e.g. Liturgy of the Bell #25862 has EffectRange=1, the real
    /// radius is in the blossom effect #25863).
    /// </summary>
    public static bool TryGetCornerCaseEffectRange(uint actionId, out byte effectRange)
    {
        // A direct value always wins over taking the range from another action.
        if (EffectRangeCornerCases.EffectRangeOverride.TryGetValue(actionId, out effectRange))
            return true;

        effectRange = 0;
        if (!EffectRangeCornerCases.EffectRangeSourceAction.TryGetValue(actionId, out var sourceActionId))
            return false;

        var source = GetActionRow(sourceActionId);
        if (!source.HasValue) return false;

        effectRange = source.Value.EffectRange;
        return true;
    }

    /// <summary>
    /// Actions that are drawn as a bidirected line (forwards and backwards from the caster)
    /// instead of the shape their CastType describes.
    /// </summary>
    public static bool IsBidirectedLineAction(uint actionId)
        => BidirectedLineActions.Predefined.Contains(actionId);

    /// <summary>
    /// Extra rotation (radians) of a cross AoE, e.g. the 45 degree offset of Southern Cross.
    /// </summary>
    public static bool TryGetCrossRotationOffset(uint actionId, out float rotationOffset)
        => CrossRotationOffsetMap.Predefined.TryGetValue(actionId, out rotationOffset);

    /// <summary>
    /// Duration of an effect in seconds - for actions whose area stays on the ground for a
    /// while (e.g. Liturgy of the Bell). The area of these actions is drawn for the whole
    /// duration of the effect instead of the configured persist time.
    /// </summary>
    /// <remarks>
    /// Lookup order: user override -> predefined map -> Config.PersistSeconds.
    /// A user override of 0 explicitly means "use the global persist time".
    /// </remarks>
    public static bool TryGetEffectDuration(uint actionId, out float seconds)
    {
        // A customised entry always wins over the predefined one.
        if (effectDurationList.TryGetCustomised(actionId, out var item) && item != null)
        {
            seconds = item.Seconds;
            return item.Seconds > 0f;
        }

        return EffectDurationMap.Predefined.TryGetValue(actionId, out seconds);
    }

    /// <summary>
    /// True when the action has a lifetime of its own (predefined or customised). Those areas
    /// are replaced when the action is used again and are bound to the status effect.
    /// </summary>
    public static bool HasEffectLifetime(uint actionId)
        => effectDurationList.HasLifetime(actionId);

    /// <summary>
    /// All predefined effect durations - shown in the effect duration editor.
    /// </summary>
    public static IEnumerable<KeyValuePair<uint, float>> GetPredefinedEffectDurations()
        => EffectDurationMap.Predefined;

    /// <summary>
    /// Name of the status effect that belongs to a long lasting ground effect. As long as the
    /// status is active, the area is drawn - when it disappears, the area is removed.
    /// </summary>
    public static bool TryGetEffectStatusName(uint actionId, [NotNullWhen(true)] out string? statusName)
        => EffectStatusMap.Predefined.TryGetValue(actionId, out statusName);

    public static float ConeAoEDefaultAngleCycles
        => ConeAoEAngleMap.DefaultAngleCycles;

    public static bool TryGetDonutAoERadius(uint actionId, out byte radius)
        => DonutAoERadiusMap.Predefined.TryGetValue(actionId, out radius);

    // Known additional effect mappings (actionId -> additional effect actionIds)
    // These are actions that trigger additional effects with different actionIds in ActionEffectHandler.Receive
    private static readonly FrozenDictionary<uint, ImmutableArray<uint>> AdditionalEffectsMap =
        new Dictionary<uint, ImmutableArray<uint>>
        {
            // Pneuma (SGE) - the action triggers the additional effect #27524
            { 24318, ImmutableArray.Create(27524u) },

            // Pneuma (SGE PvP) - the action triggers the additional effect #29706
            { 29260, ImmutableArray.Create(29706u) },
        }.ToFrozenDictionary();

    public static bool TryGetActionWithAdditionalEffects(uint actionId, out ImmutableArray<uint> additionalActionIds)
    {
        return AdditionalEffectsMap.TryGetValue(actionId, out additionalActionIds);
    }

    public static bool AreRelatedPlayerTriggeredActions(uint primaryActionId, uint secondaryActionId)
    {
        if (primaryActionId == secondaryActionId) return true;

        // An explicit mapping is authoritative and must not be rejected by the heuristic
        // player-action gate below.
        if (TryGetActionWithAdditionalEffects(primaryActionId, out var additionals)
            && additionals.Contains(secondaryActionId)) return true;
        if (TryGetActionWithAdditionalEffects(secondaryActionId, out additionals)
            && additionals.Contains(primaryActionId)) return true;

        var row1 = GetActionRow(primaryActionId);
        var row2 = GetActionRow(secondaryActionId);
        if (!row1.HasValue || !row2.HasValue || !IsPlayerTriggeredAction(row1) || !IsPlayerTriggeredAction(row2)) return false;
        return row1.Value.Name.ToString() == row2.Value.Name.ToString();
    }

    public static bool ShouldNotUseCachedSeq(uint actionId)
        => NoCachedSeqActions.Set.Contains(actionId);

    #endregion

    #region Customisation Public API

    public static bool AddToActionBlacklist(uint actionId)
        => actionBlacklist.Add(actionId);

    public static bool RemoveFromActionBlacklist(uint actionId)
        => actionBlacklist.Remove(actionId);

    public static bool AddToAoETypeList(uint actionId, byte castType, ActionHarmfulness harmfulness)
        => aoeTypeOverridingList.Add(new AoETypeDataItem(actionId, castType, harmfulness));

    public static bool RemoveFromAoETypeList(uint actionId)
        => aoeTypeOverridingList.Remove(actionId);

    public static bool AddToConeAoEAngleList(uint actionId, float centralAngleCycles, float rotationOffset)
        => coneAoEAngleOverridingList.Add(new ConeAoEAngleDataItem(actionId, centralAngleCycles, rotationOffset));

    public static bool RemoveFromConeAoEAngleList(uint actionId)
        => coneAoEAngleOverridingList.Remove(actionId);

    public static bool AddToEffectDurationList(uint actionId, float seconds)
        => effectDurationList.Add(new EffectDurationDataItem(actionId, seconds));

    public static bool RemoveFromEffectDurationList(uint actionId)
        => effectDurationList.Remove(actionId);

    #endregion
}

// Data containers for config persistence
internal class ActionBlacklist
{
    private readonly Configuration _config;
    private HashSet<uint> _blacklist = new();

    public ActionBlacklist(Configuration config)
    {
        _config = config;
        Reload();
    }

    public void Reload() => _blacklist = _config.ActionBlacklist?.ToHashSet() ?? new HashSet<uint>();

    public void Save(bool writeToFile = false)
    {
        _config.ActionBlacklist = _blacklist.ToArray();
        if (writeToFile) _config.Save();
    }

    public bool Contains(uint actionId)
        => _blacklist.Contains(actionId) || RuledOutActions.Predefined.Contains(actionId);

    public bool Add(uint actionId)
    {
        if (_blacklist.Add(actionId))
        {
            Save(true);
            return true;
        }
        return false;
    }

    public bool Remove(uint actionId)
    {
        if (_blacklist.Remove(actionId))
        {
            Save(true);
            return true;
        }
        return false;
    }

}

internal class AoETypeOverridingList
{
    private readonly Configuration _config;
    private Dictionary<uint, AoETypeDataItem> _overrides = new();

    public AoETypeOverridingList(Configuration config)
    {
        _config = config;
        Reload();
    }

    public void Reload()
    {
        _overrides = _config.AoETypeList?.ToDictionary(x => x.ActionId, x => x) ?? new Dictionary<uint, AoETypeDataItem>();
    }

    public void Save(bool writeToFile = false)
    {
        _config.AoETypeList = _overrides.Values.ToArray();
        if (writeToFile) _config.Save();
    }

    // Customised entries take precedence over the predefined ones.
    public bool TryGet(uint actionId, out AoETypeDataItem? item)
        => _overrides.TryGetValue(actionId, out item)
        || AoETypeOverridingMap.Predefined.TryGetValue(actionId, out item);

    public bool Add(AoETypeDataItem item)
    {
        _overrides[item.ActionId] = item;
        Save(true);
        return true;
    }

    public bool Remove(uint actionId)
    {
        if (_overrides.Remove(actionId))
        {
            Save(true);
            return true;
        }
        return false;
    }

}

internal class ConeAoEAngleOverridingList
{
    private readonly Configuration _config;
    private Dictionary<uint, ConeAoEAngleDataItem> _overrides = new();

    public ConeAoEAngleOverridingList(Configuration config)
    {
        _config = config;
        Reload();
    }

    public void Reload()
    {
        _overrides = _config.ConeAoeAngleList?.ToDictionary(x => x.ActionId, x => x) ?? new Dictionary<uint, ConeAoEAngleDataItem>();
    }

    public void Save(bool writeToFile = false)
    {
        _config.ConeAoeAngleList = _overrides.Values.ToArray();
        if (writeToFile) _config.Save();
    }

    // Customised entries take precedence over the predefined ones.
    public bool TryGet(uint actionId, out ConeAoEAngleDataItem? item)
        => _overrides.TryGetValue(actionId, out item)
        || ConeAoEAngleMap.PredefinedActionMap.TryGetValue(actionId, out item);

    public bool Add(ConeAoEAngleDataItem item)
    {
        _overrides[item.ActionId] = item;
        Save(true);
        return true;
    }

    public bool Remove(uint actionId)
    {
        if (_overrides.Remove(actionId))
        {
            Save(true);
            return true;
        }
        return false;
    }

}

/// <summary>
/// Per action overrides for the lifetime of a drawn area. A customised entry takes precedence
/// over the predefined durations.
/// </summary>
internal class EffectDurationList
{
    private readonly Configuration _config;
    private Dictionary<uint, EffectDurationDataItem> _overrides = new();

    public EffectDurationList(Configuration config)
    {
        _config = config;
        Reload();
    }

    public void Reload()
    {
        _overrides = _config.EffectDurationList?.ToDictionary(x => x.ActionId, x => x)
                     ?? new Dictionary<uint, EffectDurationDataItem>();
    }

    public void Save(bool writeToFile = false)
    {
        _config.EffectDurationList = _overrides.Values.ToArray();
        if (writeToFile) _config.Save();
    }

    /// <summary>
    /// The customised duration of an action - 0 means that the global persist time is used.
    /// </summary>
    public bool TryGetCustomised(uint actionId, out EffectDurationDataItem? item)
        => _overrides.TryGetValue(actionId, out item);

    /// <summary>
    /// True when the action has a lifetime of its own (predefined or customised). Those areas
    /// are replaced when the action is used again and are bound to the status effect.
    /// </summary>
    public bool HasLifetime(uint actionId)
        => _overrides.ContainsKey(actionId) || EffectDurationMap.Predefined.ContainsKey(actionId);

    public bool Add(EffectDurationDataItem item)
    {
        _overrides[item.ActionId] = item;
        Save(true);
        return true;
    }

    public bool Remove(uint actionId)
    {
        if (_overrides.Remove(actionId))
        {
            Save(true);
            return true;
        }
        return false;
    }

}

// Predefined data maps

/// <summary>
/// Actions whose CastType in the action sheet does not describe their actual AoE shape.
/// </summary>
internal static class AoETypeOverridingMap
{
    public static readonly FrozenDictionary<uint, AoETypeDataItem> Predefined =
        new Dictionary<uint, AoETypeDataItem>
        {
            // Passage of Arms (PLD) - the action data says "line", in-game it is a cone.
            { 7385, new AoETypeDataItem(7385, (byte)ActionAoEType.Cone, ActionHarmfulness.Beneficial) },
            // Flamethrower (MCH) - the action data says "single target", in-game it is a cone.
            { 7418, new AoETypeDataItem(7418, (byte)ActionAoEType.Cone, ActionHarmfulness.Harmful) },
        }.ToFrozenDictionary();
}

/// <summary>
/// Central angles of cone AoEs that do not follow the generic range based defaults.
/// </summary>
internal static class ConeAoEAngleMap
{
    /// <summary>
    /// All central angles are in cycles (1 cycle = 360 degrees).
    /// </summary>
    public const float DefaultAngleCycles = 1f / 3f;

    /// <summary>
    /// Generic defaults by effect range of the action.
    /// </summary>
    public static readonly FrozenDictionary<byte, float> DefaultAnglesByRange = new Dictionary<byte, float>
    {
        { 6, .25f },
        { 8, 1f / 3f },
        { 12, .25f },
    }.ToFrozenDictionary();

    /// <summary>
    /// Action specific overrides (angle and optional rotation offset in radians).
    /// </summary>
    public static readonly FrozenDictionary<uint, ConeAoEAngleDataItem> PredefinedActionMap =
        new Dictionary<uint, ConeAoEAngleDataItem>
        {
            // PvE
            { 7385, new ConeAoEAngleDataItem(7385, 1f / 3f, MathF.PI) },    // Passage of Arms (PLD)
            { 7418, new ConeAoEAngleDataItem(7418, .25f, 0f) },               // Flamethrower (MCH)

            { 24392, new ConeAoEAngleDataItem(24392, .5f, 0f) },             // Grim Swathe (RPR)
            { 24384, new ConeAoEAngleDataItem(24384, .5f, 0f) },             // Guillotine (RPR)
            { 24397, new ConeAoEAngleDataItem(24397, .5f, 0f) },             // Grim Reaping (RPR)
            { 24400, new ConeAoEAngleDataItem(24400, .5f, 0f) },             // Lemure's Scythe (RPR)
            { 25791, new ConeAoEAngleDataItem(25791, 1f / 3f, 0f) },         // Fan Dance IV (DNC)

            // PvP
            { 29428, new ConeAoEAngleDataItem(29428, .25f, 0f) },            // Fan Dance (DNC PvP)
            { 29547, new ConeAoEAngleDataItem(29547, .5f, 0f) },             // Grim Swathe (RPR PvP)
            { 29548, new ConeAoEAngleDataItem(29548, .5f, 0f) },             // Lemure's Slice (RPR PvP)

            // BLU - most cone AoEs with effect range 6 are 90 degrees, but there are exceptions
            { 11390, new ConeAoEAngleDataItem(11390, .25f, 0f) },            // Aqua Breath (BLU)
            { 11403, new ConeAoEAngleDataItem(11403, .25f, 0f) },            // Faze (BLU)
            { 11399, new ConeAoEAngleDataItem(11399, 1f / 3f, 0f) },         // The Look (BLU)
            { 11388, new ConeAoEAngleDataItem(11388, .25f, 0f) },            // Bad Breath (BLU)
            { 11430, new ConeAoEAngleDataItem(11430, 2f / 3f, 0f) },         // Glass Dance (BLU)
            { 18296, new ConeAoEAngleDataItem(18296, 1f / 12f, 0f) },        // Protean Wave (BLU)
            { 18323, new ConeAoEAngleDataItem(18323, 1f / 3f, 0f) },         // Surpanakha (BLU)
            { 23288, new ConeAoEAngleDataItem(23288, .25f, 0f) },            // Phantom Flurry (BLU)
            { 23289, new ConeAoEAngleDataItem(23289, .5f, 0f) },             // Phantom Flurry 2nd phase (BLU)
        }.ToFrozenDictionary();
}

/// <summary>
/// Actions that are never drawn - they have misleading data or no useful AoE at all.
/// </summary>
internal static class RuledOutActions
{
    public static readonly FrozenSet<uint> Predefined = new HashSet<uint>
    {
        2262,   // Shukuchi (NIN)
        29513,  // Shukuchi (NIN PvP)
        29551,  // Regress (RPR PvP)
        11401,  // Loom (BLU)
        21069,  // Maelstrom Aetheryte Ticket (item action collides with "Absolute Protect")
    }.ToFrozenSet();
}

/// <summary>
/// Actions whose effect range in the action sheet is a placeholder - the real value has to be
/// taken from another action.
/// </summary>
internal static class EffectRangeCornerCases
{
    public static readonly FrozenDictionary<uint, uint> EffectRangeSourceAction =
        new Dictionary<uint, uint>
        {
            // Liturgy of the Bell (placing) (WHM) - the sheet has EffectRange=1, the radius of
            // the blossom (20y) is stored in the bell effect #25863.
            { 25862, 25863 },
        }.ToFrozenDictionary();

    /// <summary>Direct EffectRange corrections for actions whose sheet value is unusable.</summary>
    public static readonly FrozenDictionary<uint, byte> EffectRangeOverride =
        new Dictionary<uint, byte>
        {
            // Hissatsu: Soten (SAM PvP) - EffectRange of 1 is from the old PvP Soten skill.
            { 29532, 1 },
        }.ToFrozenDictionary();
}

/// <summary>
/// Actions drawn as a bidirected line (forwards and backwards from the caster).
/// </summary>
internal static class BidirectedLineActions
{
    public static readonly FrozenSet<uint> Predefined = new HashSet<uint>
    {
        29097,  // Eventide (DRK PvP) - the original effect range is front + back in total
    }.ToFrozenSet();
}

/// <summary>
/// Extra rotation (radians) of cross AoEs whose arms are not aligned with the target.
/// </summary>
internal static class CrossRotationOffsetMap
{
    public static readonly FrozenDictionary<uint, float> Predefined =
        new Dictionary<uint, float>
        {
            // Southern Cross (white/black) (RDM PvP) - seems to have a 45 degree offset.
            { 29704, -MathF.PI / 4 },
            { 29705, -MathF.PI / 4 },
        }.ToFrozenDictionary();
}

/// <summary>
/// Duration of the effects of actions that leave an area on the ground for a while. The area is
/// drawn for the whole duration of the effect instead of the configured persist time.
/// The values are verified against consolegameswiki.
/// </summary>
internal static class EffectDurationMap
{
    public static readonly FrozenDictionary<uint, float> Predefined =
        new Dictionary<uint, float>
        {
            // Liturgy of the Bell (WHM) - the blossom lasts 20s (#25862 placing, #25863 blossom).
            // #25864 is NOT in this map: it is the action the bell object performs when the
            // blossom expires (the final heal) - it must not keep an area alive for another 20s.
            { 25862, 20f },
            { 25863, 20f },

            // Asylum (WHM) - the veil of succor lasts 24s.
            { 3569, 24f },

            // Salted Earth (DRK) - the patch of salt lasts 15s. (#25756 is the detonation of the
            // patch - it is a one time hit and therefore not in this map.)
            { 3639, 15f },
        }.ToFrozenDictionary();
}

/// <summary>
/// Status effect that belongs to a long lasting ground effect. As long as the status is on the
/// caster, the drawn area is shown. When the status disappears (effect replaced, caster died,
/// effect expired) the area is removed immediately - even if the duration from the action sheet
/// has not run out yet.
/// </summary>
/// <remarks>
/// The names are the raw (english) names of the status sheet. They are resolved to the real
/// status ids at runtime, so all variants of a status (e.g. "Asylum" with and without the
/// "Enhanced Asylum" trait) are covered.
/// </remarks>
internal static class EffectStatusMap
{
    public static readonly FrozenDictionary<uint, string> Predefined =
        new Dictionary<uint, string>
        {
            // Liturgy of the Bell (WHM) - the caster gets 5 stacks of "Liturgy of the Bell".
            { 25862, "Liturgy of the Bell" },
            { 25863, "Liturgy of the Bell" },

            // Asylum (WHM) - the caster gets the "Asylum" status.
            { 3569, "Asylum" },

            // Salted Earth (DRK) - the caster gets the "Salted Earth" status.
            { 3639, "Salted Earth" },
        }.ToFrozenDictionary();
}

/// <summary>
/// Actions whose harmfulness (Action.Unknown46) does not match their actual effect.
/// </summary>
/// <remarks>
/// The sheet is mostly correct (1 = harmful, 2 = beneficial), but there are two groups of
/// wrong entries:
/// <list type="bullet">
/// <item>All grounded attacking AoEs have 2 (= beneficial) - Doton, Salted Earth, ...</item>
/// <item>The 7.x "Wildfire Weakener" effects (BRD) have 2 although they weaken enemies</item>
/// </list>
/// Everything else (e.g. Veraero II, the Catastrophes, Asylum, Lux Solaris, Liturgy of the
/// Bell) is already correct in the sheet and therefore needs no entry.
/// </remarks>
internal static class HarmfulnessMap
{
    public static readonly FrozenDictionary<uint, ActionHarmfulness> Predefined =
        new Dictionary<uint, ActionHarmfulness>
        {
            { 2270, ActionHarmfulness.Harmful },     // Doton (NIN) - sheet says 2
            { 3571, ActionHarmfulness.Both },        // Assize (WHM)
            { 3639, ActionHarmfulness.Harmful },     // Salted Earth (DRK) - sheet says 2
            { 7439, ActionHarmfulness.Both },        // Earthly Star (AST) - placement
            { 7440, ActionHarmfulness.Both },        // Stellar Burst (AST) - pet-like effect
            { 7441, ActionHarmfulness.Both },        // Stellar Explosion (AST) - pet-like effect
            { 16193, ActionHarmfulness.Both },       // Single Technical Finish (DNC)
            { 16194, ActionHarmfulness.Both },       // Double Technical Finish (DNC)
            { 16195, ActionHarmfulness.Both },       // Triple Technical Finish (DNC)
            { 16196, ActionHarmfulness.Both },       // Quadruple Technical Finish (DNC)
            { 16544, ActionHarmfulness.Beneficial }, // Fey Blessing (SCH) - pet action
            { 16553, ActionHarmfulness.Beneficial }, // Celestial Opposition (AST) - sheet says 1
            { 25874, ActionHarmfulness.Both },       // Macrocosmos (AST)

            // Grounded / ground targeted attacks - the sheet marks them as beneficial.
            { 18778, ActionHarmfulness.Harmful },    // Horrid Roar (WAR) - sheet says 2
            { 13002, ActionHarmfulness.Harmful },    // Refresh L (PLD) - sheet says 2

            // 7.x BRD wildfire effects - they weaken the enemies, the sheet says 2.
            { 46994, ActionHarmfulness.Harmful },    // G1 Wildfire Weakener
            { 46995, ActionHarmfulness.Harmful },    // G2 Wildfire Weakener
            { 46996, ActionHarmfulness.Harmful },    // G1 Wildwave Weakener
            { 46997, ActionHarmfulness.Harmful },    // G2 Wildwave Weakener
            { 46998, ActionHarmfulness.Harmful },    // G1 Wildearth Weakener
            { 46999, ActionHarmfulness.Harmful },    // G2 Wildearth Weakener
            { 47000, ActionHarmfulness.Harmful },    // G1 Wildthunder Weakener
            { 47001, ActionHarmfulness.Harmful },    // G2 Wildthunder Weakener
            { 47002, ActionHarmfulness.Harmful },    // G1 Wildgale Weakener
            { 47003, ActionHarmfulness.Harmful },    // G2 Wildgale Weakener
            { 47004, ActionHarmfulness.Harmful },    // G1 Wildfreeze Weakener
            { 47005, ActionHarmfulness.Harmful },    // G2 Wildfreeze Weakener

            { 29094, ActionHarmfulness.Both },       // Salted Earth (DRK PvP)
            { 29130, ActionHarmfulness.Harmful },    // Relentless Rush (GNB PvP)
            { 29229, ActionHarmfulness.Both },       // Seraph Strike (WHM PvP)
            { 29234, ActionHarmfulness.Both },       // Deployment Tactics (SCH PvP)
            { 29253, ActionHarmfulness.Both },       // Macrocosmos (AST PvP)
            { 29255, ActionHarmfulness.Both },       // Celestial River (AST PvP)
            { 29266, ActionHarmfulness.Both },       // Mesotes (SGE PvP)
            { 29267, ActionHarmfulness.Both },       // Mesotes (SGE PvP) after #29266
            { 29412, ActionHarmfulness.Both },       // Bishop Autoturret (MCH PvP)
            { 29413, ActionHarmfulness.Both },       // Aether Mortar (MCH PvP) after #29412
            { 29422, ActionHarmfulness.Harmful },    // Honing Dance (DNC PvP)
            { 29423, ActionHarmfulness.Both },       // Honing Ovation (DNC PvP)
            { 29424, ActionHarmfulness.Both },       // Honing Ovation (DNC PvP)
            { 29425, ActionHarmfulness.Both },       // Honing Ovation (DNC PvP)
            { 29426, ActionHarmfulness.Both },       // Honing Ovation (DNC PvP)
            { 29427, ActionHarmfulness.Both },       // Honing Ovation (DNC PvP)
            { 29470, ActionHarmfulness.Both },       // Honing Ovation (DNC PvP) - used directly
            { 29514, ActionHarmfulness.Harmful },    // Doton (NIN PvP)
            { 29673, ActionHarmfulness.Harmful },    // Summon Bahamut (SMN PvP)
            { 29685, ActionHarmfulness.Both },       // Verholy (RDM PvP)
            { 41498, ActionHarmfulness.Both },       // Southern Cross (RDM PvP) - current action id
            { 29704, ActionHarmfulness.Both },       // Southern Cross (RDM PvP) white
            { 29705, ActionHarmfulness.Both },       // Southern Cross (RDM PvP) black
            { 29706, ActionHarmfulness.Beneficial }, // Pneuma (SGE PvP) additional circle
        }.ToFrozenDictionary();
}

internal static class DonutAoERadiusMap
{
    public static readonly FrozenDictionary<uint, byte> Predefined =
        new Dictionary<uint, byte>
        {
            // The Dragon's Voice (BLU): 20y outer radius, the inner 8y are safe.
            { 11420, 8 },
        }.ToFrozenDictionary();
}

internal static class NoCachedSeqActions
{
    public static readonly FrozenSet<uint> Set = new HashSet<uint>
    {
        29557,  // Relentless Rush (GNB PvP) (persistent effect following #29130)
        29558,  // Honing Dance (DNC PvP) (persistent effect following #29422)
    }.ToFrozenSet();
}

public sealed record AoETypeDataItem(
    uint ActionId,
    byte CastType,
    ActionHarmfulness Harmfulness);

public sealed record ConeAoEAngleDataItem(
    uint ActionId,
    float CentralAngleCycles,
    float RotationOffset);

/// <summary>
/// Customised lifetime of a drawn area. A value of 0 means that the global persist time is
/// used for that action.
/// </summary>
public sealed record EffectDurationDataItem(
    uint ActionId,
    float Seconds);
