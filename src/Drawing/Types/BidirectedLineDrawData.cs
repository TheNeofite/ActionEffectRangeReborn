using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing.Types;

/// <summary>
/// A line AoE that extends equally in front of and behind the caster (e.g. Eventide, DRK PvP).
/// </summary>
public sealed class BidirectedLineDrawData : DrawData
{
    public readonly Vector3 Origin;
    public readonly float Rotation;
    public readonly float HalfLength;
    public readonly float Width;

    public BidirectedLineDrawData(Vector3 origin, float rotation, float halfLength, float width,
        uint ringColour, uint fillColour)
        : base(ringColour, fillColour)
    {
        Origin = origin;
        Rotation = rotation;
        HalfLength = halfLength;
        Width = width;
    }

    public override void Draw(ImDrawListPtr drawList)
    {
        if (HalfLength <= 0f || Width <= 0f) return;

        var forward = new Vector3(MathF.Sin(Rotation), 0f, MathF.Cos(Rotation));
        var nearEnd = Origin - forward * HalfLength;
        var farEnd = Origin + forward * HalfLength;

        DrawRect(drawList, Width, nearEnd, farEnd, forward);
    }
}
