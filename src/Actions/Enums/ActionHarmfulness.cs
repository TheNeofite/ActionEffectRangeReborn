using System;

namespace ActionEffectRangeReborn.Actions.Enums;

[Flags]
public enum ActionHarmfulness : byte
{
    None = 0,
    Harmful = 1,
    Beneficial = 2,
    /// <summary>Action has both a harmful and a beneficial effect (e.g. Technical Finish).</summary>
    Both = Harmful | Beneficial,
}