using ActionEffectRangeReborn.Helpers;
using System.Numerics;

namespace ActionEffectRangeReborn.Actions;

/// <summary>
/// Snapshot of player state at cast time (UseAction / UseActionLocation)
/// </summary>
public readonly record struct SeqSnapshot(
    ushort Sequence,
    uint ActionId,
    Vector3 PlayerPosition,
    Vector3 TargetPosition,
    float PlayerRotation,
    DateTime Time
)
{
    // The snapshot of the cast that is currently running must survive the whole cast time,
    // however long it is. Only after the cast ended does the normal expiry apply (latency).
    public bool IsExpired
        => (DateTime.Now - Time).TotalSeconds > Game.SeqExpiry
        && !(ActionManagerHelper.IsCasting && ActionManagerHelper.CastingActionId == ActionId);
}
