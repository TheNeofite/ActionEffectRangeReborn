using ActionEffectRangeReborn.Actions.Enums;

namespace ActionEffectRangeReborn.Actions.EffectRange;

public abstract class EffectRangeData
{
    public readonly uint ActionId;
    public readonly ActionCategory Category;
    public readonly bool IsGTAction;
    public readonly ActionHarmfulness Harmfulness;
    public readonly sbyte Range;
    public readonly byte EffectRange;
    public readonly byte XAxisModifier;
    public readonly byte CastType;

    public readonly bool IsOriginal;

    protected EffectRangeData(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, bool isOriginal = false)
    {
        ActionId = actionId;
        Category = (ActionCategory)actionCategory;
        IsGTAction = isGT;
        Harmfulness = harmfulness;
        Range = range;
        EffectRange = effectRange;
        XAxisModifier = xAxisModifier;
        CastType = castType;
        IsOriginal = isOriginal;
    }

    // 3 AOÉ Categories:
    // 1. EnemyCenteredCircle - AoE on/around target (Veraero II, Verthunder II)
    // 2. DirectionalCone/Line - AoE from player toward target (Scattergun)
    // 3. SelfCenteredCircle - AoE around player (Holy III)

    public enum AoEKind
    {
        None,
        EnemyCenteredCircle,    // Circle around target (GT or targeted enemy)
        DirectionalCone,        // Cone from player toward target
        DirectionalLine,        // Line from player toward target
        BidirectedLine,         // Line extending in front of and behind the caster
        SelfCenteredCircle,     // Circle around player (self-cast or no target)
        EnemyCenteredDonut,     // Ring around a target
        SelfCenteredDonut,      // Ring around the caster
        Cross,                  // Two perpendicular rectangles around a target
    }

    public abstract AoEKind Kind { get; }

    /// <summary>
    /// Factory method - creates appropriate EffectRangeData subclass based on determined Kind.
    /// Inference logic should be done in EffectRangeDataManager.NewData() before calling this.
    /// </summary>
    public static EffectRangeData Create(uint actionId,
        uint actionCategory, bool isGT, ActionHarmfulness harmfulness,
        sbyte range, byte effectRange, byte xAxisModifier,
        byte castType, AoEKind kind, bool isOriginal = false)
    {
        return kind switch
        {
            AoEKind.EnemyCenteredCircle => new EnemyCenteredCircle(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal),
            AoEKind.DirectionalCone => new DirectionalCone(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal),
            AoEKind.DirectionalLine => new DirectionalLine(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal),
            AoEKind.BidirectedLine => new BidirectedLine(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal),
            AoEKind.SelfCenteredCircle => new SelfCenteredCircle(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal),
            AoEKind.EnemyCenteredDonut or AoEKind.SelfCenteredDonut
                => new DonutEffectRangeData(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal: isOriginal),
            AoEKind.Cross => new CrossEffectRangeData(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal: isOriginal),
            _ => new NonAoEEffectRangeData(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal),
        };
    }

    public override string ToString() =>
        $"{GetType().Name}{{ ActionId: {ActionId}, Category: {Category}, " +
        $"IsGT: {IsGTAction}, Harmfulness: {Harmfulness}, " +
        $"Range: {Range}, EffectRange: {EffectRange}, XAxisModifier: {XAxisModifier}, " +
        $"CastType: {CastType}, Kind: {Kind}, IsOriginal: {IsOriginal} }}";

    protected virtual string AdditionalFieldsToString() => string.Empty;
}

// === 3 Main AoE Types ===

// 1. Enemy-Centered Circle (Veraero II, Verthunder II, GT spells)
public class EnemyCenteredCircle : EffectRangeData
{
    public override AoEKind Kind => AoEKind.EnemyCenteredCircle;

    public EnemyCenteredCircle(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    { }
}

// 2a. Directional Cone - from player toward target (Scattergun)
public class DirectionalCone : EffectRangeData
{
    public override AoEKind Kind => AoEKind.DirectionalCone;
    public float CentralAngleCycles { get; set; }
    public float RotationOffset { get; set; }

    public DirectionalCone(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    { }
}

// 2b. Directional Line - from player toward target
public class DirectionalLine : EffectRangeData
{
    public override AoEKind Kind => AoEKind.DirectionalLine;

    /// <summary>Extra rotation of the line in radians (applied on top of the cast direction).</summary>
    public float RotationOffset { get; set; }

    public DirectionalLine(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    { }
}

// 2c. Bidirected Line - centred on the caster, extending forwards and backwards
// (e.g. Eventide, DRK PvP). The sheet effect range describes the total length.
public class BidirectedLine : EffectRangeData
{
    public override AoEKind Kind => AoEKind.BidirectedLine;

    /// <summary>Extra rotation of the line in radians (applied on top of the cast direction).</summary>
    public float RotationOffset { get; set; }

    public BidirectedLine(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    { }
}

// 3a. Self-Centered Circle (Holy III, etc.) - around player
public class SelfCenteredCircle : EffectRangeData
{
    public override AoEKind Kind => AoEKind.SelfCenteredCircle;

    public SelfCenteredCircle(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    { }
}

/// <summary>A donut/ring AoE. Range 0 centres it on the caster, otherwise on the target.</summary>
public class DonutEffectRangeData : EffectRangeData
{
    public override AoEKind Kind => Range == 0 ? AoEKind.SelfCenteredDonut : AoEKind.EnemyCenteredDonut;

    /// <summary>The safe inner radius. Zero means a full circle until a predefined value is applied.</summary>
    public byte InnerRadius { get; }

    public DonutEffectRangeData(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, byte innerRadius = 0, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    {
        InnerRadius = innerRadius;
    }
}

/// <summary>Two perpendicular rectangular arms centred on the target.</summary>
public class CrossEffectRangeData : EffectRangeData
{
    public override AoEKind Kind => AoEKind.Cross;

    /// <summary>Extra rotation of the cross in radians (e.g. the 45 degree offset of Southern Cross).</summary>
    public float RotationOffset { get; }

    public CrossEffectRangeData(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, float rotationOffset = 0f, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    {
        RotationOffset = rotationOffset;
    }

    public CrossEffectRangeData(EffectRangeData original, float rotationOffset)
        : this(original.ActionId, (uint)original.Category, original.IsGTAction,
            original.Harmfulness, original.Range, original.EffectRange,
            original.XAxisModifier, original.CastType, rotationOffset, isOriginal: original.IsOriginal)
    { }
}

// Fallback for non-AoE
public class NonAoEEffectRangeData : EffectRangeData
{
    public override AoEKind Kind => AoEKind.None;

    public NonAoEEffectRangeData(uint actionId, uint actionCategory, bool isGT,
        ActionHarmfulness harmfulness, sbyte range, byte effectRange,
        byte xAxisModifier, byte castType, bool isOriginal = false)
        : base(actionId, actionCategory, isGT, harmfulness, range, effectRange, xAxisModifier, castType, isOriginal)
    { }
}
