using ActionEffectRangeReborn.Actions.Data;
using ActionEffectRangeReborn.Actions.Enums;
using Lumina.Excel.Sheets;
using XLAction = Lumina.Excel.Sheets.Action;
using ActionAoEType = ActionEffectRangeReborn.Actions.Enums.ActionAoEType;

namespace ActionEffectRangeReborn.Actions.EffectRange;

internal static class EffectRangeDataManager
{
    public static EffectRangeData? NewData(uint actionId)
    {
        var actionRow = ActionData.GetActionRow(actionId);
        if (!actionRow.HasValue)
        {
            Plugin.LogAoEDebug($"[EffectRangeDataManager] Action={actionId}: NO ROW FOUND in Action sheet");
            return null;
        }
        return NewData(actionRow.Value);
    }

    public static EffectRangeData? NewData(XLAction action)
    {
        uint categoryId = 0;
        var catRef = action.ActionCategory;
        if (catRef.IsValid)
        {
            categoryId = (uint)catRef.Value.RowId;
        }

        sbyte range = (sbyte)action.Range;
        byte effectRange = action.EffectRange;
        byte castType = action.CastType;
        byte xAxisModifier = action.XAxisModifier;
        bool isGT = action.TargetArea;

        // Some actions have a placeholder effect range in the sheet and store the real value in
        // another action (e.g. Liturgy of the Bell #25862 -> #25863).
        if (ActionData.TryGetCornerCaseEffectRange(action.RowId, out var cornerEffectRange))
        {
            Plugin.LogAoEDebug($"[EffectRangeDataManager] Action={action.RowId}: EffectRange {effectRange} -> {cornerEffectRange} (corner case)");
            effectRange = cornerEffectRange;
        }

        // Base harmfulness comes from Action.Unknown46. Built-in corrections are applied before
        // the user's override, so an explicit editor choice always has the final say.
        ActionHarmfulness harmfulness = ActionData.GetActionHarmfulness(action.RowId);
        if (ActionData.TryGetHarmfulness(action.RowId, out var predefinedHarmfulness))
            harmfulness = predefinedHarmfulness;

        // ========== AoE TYPE OVERRIDE ==========
        // Some actions have a CastType that does not describe their actual AoE shape
        // (e.g. Flamethrower or Passage of Arms). The override is applied BEFORE the
        // inference, so that the inference works on the corrected CastType.
        bool hasTypeOverride = false;
        if (ActionData.TryGetModifiedAoEType(action.RowId, out var typeOverride) && typeOverride != null)
        {
            if (typeOverride.CastType != castType)
                Plugin.LogAoEDebug($"[EffectRangeDataManager] Action={action.RowId}: Applying known override CastType {castType} -> {typeOverride.CastType}");
            castType = typeOverride.CastType;
            if (typeOverride.Harmfulness != ActionHarmfulness.None)
                harmfulness = typeOverride.Harmfulness;

            // A GT override also controls ground-position handling and the DrawGT filter.
            isGT = castType == (byte)ActionAoEType.GT;
            hasTypeOverride = true;
        }

        // ========== INFERENCE LOGIC (Single source of truth) ==========
        var kind = InferAoEKind(castType, isGT, effectRange, xAxisModifier, range);

        // Some actions are drawn as a bidirected line regardless of their CastType
        // (e.g. Eventide, whose sheet effect range is the total of front and back).
        if (ActionData.IsBidirectedLineAction(action.RowId))
        {
            Plugin.LogAoEDebug($"[EffectRangeDataManager] Action={action.RowId}: Bidirected line override ({kind} -> {EffectRangeData.AoEKind.BidirectedLine})");
            kind = EffectRangeData.AoEKind.BidirectedLine;
        }

        // ========== COMPREHENSIVE LOG ==========
        Plugin.LogAoEDebug($"[AoE_DEBUG] Action={action.RowId} ({action.Name})" +
            $" | CatId={categoryId} (valid={catRef.IsValid})" +
            $" | Range={range}, EffRange={effectRange}, CastType={castType}, IsGT={isGT}, XAxisMod={xAxisModifier}" +
            $" | Harm={harmfulness} | TypeOverride={hasTypeOverride}" +
            $" | Inferred Kind: {kind}" +
            $" | Name={action.Name}");

        // Don't create AoE data for single-target attacks (EffectRange=0, not GT)
        if (kind == EffectRangeData.AoEKind.None)
        {
            Plugin.LogAoEDebug($"[AoE_DEBUG] Action={action.RowId} ({action.Name}) -> SKIP: No AoE");
            return null;
        }

        var data = EffectRangeData.Create(
            action.RowId,
            categoryId,
            isGT,
            harmfulness,
            range,
            effectRange,
            xAxisModifier,
            castType,
            kind,
            isOriginal: true);

        // Cross AoEs can need an extra rotation (e.g. Southern Cross is offset by 45 degrees).
        if (data is CrossEffectRangeData cross
            && ActionData.TryGetCrossRotationOffset(action.RowId, out var crossRotationOffset))
        {
            Plugin.LogAoEDebug($"[EffectRangeDataManager] Action={action.RowId}: Cross rotation offset {crossRotationOffset:F3}rad");
            data = new CrossEffectRangeData(cross, crossRotationOffset);
        }

        return data;
    }

    /// <summary>
    /// Determines the AoE shape of an action.
    /// </summary>
    /// <remarks>
    /// The CastType column of the action sheet is the authoritative source for the AoE shape and
    /// therefore has to be evaluated first. Heuristics based on XAxisModifier must never override
    /// an explicit CastType - otherwise a cone or circle would be turned into a line and the
    /// predefined type overrides would be defeated.
    /// </remarks>
    internal static EffectRangeData.AoEKind InferAoEKind(byte castType, bool isGT, byte effectRange, byte xAxisModifier, sbyte range)
    {
        var explicitType = (ActionAoEType)castType;

        switch (explicitType)
        {
            case ActionAoEType.None:
            case ActionAoEType.SingleTarget:
                return EffectRangeData.AoEKind.None;

            case ActionAoEType.Donut:
                return range == 0
                    ? EffectRangeData.AoEKind.SelfCenteredDonut
                    : EffectRangeData.AoEKind.EnemyCenteredDonut;

            case ActionAoEType.Cross:
                return EffectRangeData.AoEKind.Cross;

            case ActionAoEType.Circle:
            case ActionAoEType.Circle2:
                // Action.Range == 0 means "point blank": the circle is centered on the caster
                // (Holy III, Overpower, Mythril Tempest, Total Eclipse, Prominence, Battle
                // Voice, ...). Every other range means the circle is centered on the target
                // (Rain of Death, Confiteor, Pitch Perfect, Excavator, ...).
                return range == 0
                    ? EffectRangeData.AoEKind.SelfCenteredCircle
                    : EffectRangeData.AoEKind.EnemyCenteredCircle;

            case ActionAoEType.GT:
                // Ground targeted effects are always centered on the targeted position.
                return EffectRangeData.AoEKind.EnemyCenteredCircle;

            case ActionAoEType.Cone:
            case ActionAoEType.Cone2:
                return EffectRangeData.AoEKind.DirectionalCone;

            case ActionAoEType.Line:
            case ActionAoEType.Line2:
            case ActionAoEType.DashAoE:
                return EffectRangeData.AoEKind.DirectionalLine;
        }

        // No usable CastType (SingleTarget = 1 or an unknown value) - infer from the remaining
        // properties of the action.
        if (effectRange == 0 && !isGT)
            return EffectRangeData.AoEKind.None;

        if (isGT)
            return EffectRangeData.AoEKind.EnemyCenteredCircle;

        // XAxisModifier holds the width of a line AoE - if it is set, the effect is a line.
        if (xAxisModifier > 0 && effectRange > 5)
            return EffectRangeData.AoEKind.DirectionalLine;

        bool isLikelyCone = effectRange > 0 && xAxisModifier == 0 && range > 0 && range <= 30;
        bool isSelfCast = range <= 0 || (range > 0 && range <= 5 && effectRange <= 10);

        if (isLikelyCone)
            return EffectRangeData.AoEKind.DirectionalCone;
        else if (isSelfCast)
            return EffectRangeData.AoEKind.SelfCenteredCircle;

        return EffectRangeData.AoEKind.DirectionalCone; // Default fallback
    }

    public static bool IsHarmfulAction(EffectRangeData data)
        => data.Harmfulness.HasFlag(ActionHarmfulness.Harmful);

    public static bool IsBeneficialAction(EffectRangeData data)
        => data.Harmfulness.HasFlag(ActionHarmfulness.Beneficial);

    /// <summary>
    /// Whether the action should be drawn at all, based on its harmfulness and the
    /// "draw harmful / draw beneficial" settings.
    /// </summary>
    /// <remarks>
    /// Actions without a known harmfulness (ActionHarmfulness.None - summons, movement
    /// abilities, ...) are not drawn at all - same as the original plugin.
    /// </remarks>
    public static bool ShouldDrawForHarmfulness(EffectRangeData data)
        => IsHarmfulAction(data) && Plugin.Config.DrawHarmful
        || IsBeneficialAction(data) && Plugin.Config.DrawBeneficial;

    internal static EffectRangeData CustomiseEffectRangeData(EffectRangeData erdata)
    {
        // NewData has already applied the final type and harmfulness exactly once. Only the
        // additional cone/donut geometry is customised here.
        var kindBefore = erdata.Kind;
        erdata = CheckConeAoEAngleOverriding(erdata);
        erdata = CheckDonutAoERadiusOverriding(erdata);
        var kindAfter = erdata.Kind;

        if (kindBefore != kindAfter)
        {
            var angle = erdata is DirectionalCone cone ? cone.CentralAngleCycles : 0f;
            Plugin.LogAoEDebug($"[Customise] Action={erdata.ActionId}: Kind changed {kindBefore} -> {kindAfter}, Angle={angle:F3}cycles");
        }

        return erdata;
    }

    private static EffectRangeData CheckConeAoEAngleOverriding(EffectRangeData original)
    {
        if (original is not DirectionalCone) return original;

        // 1. Action specific override (user configuration takes precedence over the predefined ones)
        if (ActionData.TryGetModifiedCone(original.ActionId, out var coneData)
            && coneData != null)
        {
            return CreateCone(original, coneData.CentralAngleCycles, coneData.RotationOffset);
        }

        // 2. Generic default by effect range
        if (ActionData.TryGetConeAoEDefaultAngle(original.EffectRange, out var defaultAngle))
        {
            return CreateCone(original, defaultAngle, 0f);
        }

        // 3. Fallback default angle
        return CreateCone(original, ActionData.ConeAoEDefaultAngleCycles, 0f);
    }

    private static EffectRangeData CheckDonutAoERadiusOverriding(EffectRangeData original)
    {
        if (original is not DonutEffectRangeData
            || !ActionData.TryGetDonutAoERadius(original.ActionId, out var innerRadius))
            return original;

        return new DonutEffectRangeData(
            original.ActionId, (uint)original.Category, original.IsGTAction,
            original.Harmfulness, original.Range, original.EffectRange,
            original.XAxisModifier, original.CastType, innerRadius, isOriginal: false);
    }

    private static EffectRangeData CreateCone(EffectRangeData original, float centralAngleCycles, float rotationOffset)
        => new DirectionalCone(original.ActionId, (uint)original.Category, original.IsGTAction,
            original.Harmfulness, original.Range, original.EffectRange,
            original.XAxisModifier, original.CastType, isOriginal: false)
        { CentralAngleCycles = centralAngleCycles, RotationOffset = rotationOffset };

}
