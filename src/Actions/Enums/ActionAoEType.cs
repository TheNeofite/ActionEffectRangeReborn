namespace ActionEffectRangeReborn.Actions.Enums;

/// <summary>
/// Values from Lumina Action.CastType. Verified against game data and live logs.
/// </summary>
public enum ActionAoEType : byte
{
    None = 0,
    SingleTarget = 1,
    Circle = 2,
    Cone = 3,
    Line = 4,
    Circle2 = 5,
    GT = 7,
    DashAoE = 8,
    Donut = 10,
    Cross = 11,
    Line2 = 12,
    Cone2 = 13,
}