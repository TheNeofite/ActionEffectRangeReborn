using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing.Types;

/// <summary>Two perpendicular, centred world-space rectangles forming a cross.</summary>
public sealed class CrossAoEDrawData : DrawData
{
    public readonly Vector3 Centre;
    public readonly float ArmLength;
    public readonly float Width;
    public readonly float Rotation;

    public CrossAoEDrawData(Vector3 centre, float armLength, float width, float rotation,
        uint ringColour, uint fillColour)
        : base(ringColour, fillColour)
    {
        Centre = centre;
        ArmLength = armLength;
        Width = width;
        Rotation = rotation;
    }

    public override void Draw(ImDrawListPtr drawList)
    {
        if (ArmLength <= 0f || Width <= 0f) return;

        var forward = new Vector3(MathF.Sin(Rotation), 0f, MathF.Cos(Rotation));
        var right = new Vector3(forward.Z, 0f, -forward.X);

        // Both rectangles are centred, so every arm has exactly ArmLength on either side.
        // DrawRect receives the full width, not the half width.
        DrawRect(drawList, Width,
            Centre - forward * ArmLength, Centre + forward * ArmLength, forward);
        DrawRect(drawList, Width,
            Centre - right * ArmLength, Centre + right * ArmLength, right);
    }
}
