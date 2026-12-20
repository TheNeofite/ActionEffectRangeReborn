using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing.Types;

/// <summary>
/// World-space cone/line - projects world vertices each frame.
/// Anchored at the cast-time origin with the cast-time rotation; the projection
/// handles the camera rotation.
/// </summary>
public class WorldSpaceConeDrawData : DrawData
{
    public readonly float WorldRange;
    public readonly float WorldAngleCycles;
    public readonly float WorldWidth;
    public readonly float CastRotation;
    public readonly bool IsLine;
    public readonly Vector3 Origin;
    private int _debugFrameCounter = 0;

    public WorldSpaceConeDrawData(float worldRange, float worldAngleCycles, float worldWidth,
        float castRotation, bool isLine, Vector3 origin, uint ringColour, uint fillColour)
        : base(ringColour, fillColour)
    {
        WorldRange = worldRange;
        WorldAngleCycles = worldAngleCycles;
        WorldWidth = worldWidth;
        CastRotation = castRotation;
        IsLine = isLine || worldAngleCycles == 0f;
        Origin = origin;
    }

    public override void Draw(ImDrawListPtr drawList)
    {
        var origin = Origin;
        var rotation = CastRotation;

        // Debug log (throttled - once per ~30 frames)
        if (Plugin.Config.LogDebug)
        {
            _debugFrameCounter++;
            if (_debugFrameCounter >= 30)
            {
                _debugFrameCounter = 0;
                var typeStr = IsLine ? "Line" : "Cone";
                Plugin.LogDebug($"[WorldSpaceCone] DRAW: Type={typeStr}, Origin={origin}, Rot={rotation:F3}, Range={WorldRange}, Angle={WorldAngleCycles:F3}cycles ({WorldAngleCycles*360:F1}°), Width={WorldWidth:F2}");
            }
        }

        // Calculate world-space direction
        var forward = new Vector3(MathF.Sin(rotation), 0f, MathF.Cos(rotation));
        var halfAngle = WorldAngleCycles * MathF.PI;

        if (IsLine)
        {
            DrawLine(drawList, origin, forward);
        }
        else
        {
            DrawCone(drawList, origin, rotation, halfAngle);
        }
    }

    private void DrawLine(ImDrawListPtr drawList, Vector3 origin, Vector3 forward)
    {
        var farEnd = origin + forward * WorldRange;
        DrawRect(drawList, WorldWidth, origin, farEnd, forward);
    }

    private void DrawCone(ImDrawListPtr drawList, Vector3 origin, float rotation, float halfAngle)
    {
        var numSegments = Math.Max(16, Plugin.Config.NumSegments / 4);
        var range = WorldRange;

        // The apex has to be projectable, otherwise the fan cannot be built.
        if (!Projection.WorldToScreen(origin, out var originScreen, out _)) return;

        // Draw filled cone (triangles from origin to arc)
        if (Plugin.Config.Filled && FillColour != 0)
        {
            for (int i = 0; i < numSegments; i++)
            {
                var a1 = rotation - halfAngle + (float)i / numSegments * 2 * halfAngle;
                var a2 = rotation - halfAngle + (float)(i + 1) / numSegments * 2 * halfAngle;

                var p1w = new Vector3(origin.X + range * MathF.Sin(a1), origin.Y, origin.Z + range * MathF.Cos(a1));
                var p2w = new Vector3(origin.X + range * MathF.Sin(a2), origin.Y, origin.Z + range * MathF.Cos(a2));

                if (!Projection.WorldToScreen(p1w, out var p1s, out _)) continue;
                if (!Projection.WorldToScreen(p2w, out var p2s, out _)) continue;

                drawList.AddTriangleFilled(originScreen, p1s, p2s, FillColour);
            }
        }

        // Draw outline (origin to arc edges + arc)
        if (Plugin.Config.OuterRing)
        {
            // Left edge
            var leftDir = rotation - halfAngle;
            var leftEnd = new Vector3(origin.X + range * MathF.Sin(leftDir), origin.Y, origin.Z + range * MathF.Cos(leftDir));
            if (Projection.WorldToScreen(leftEnd, out var leftScreen, out _))
                drawList.AddLine(originScreen, leftScreen, RingColour, Plugin.Config.Thickness);

            // Right edge
            var rightDir = rotation + halfAngle;
            var rightEnd = new Vector3(origin.X + range * MathF.Sin(rightDir), origin.Y, origin.Z + range * MathF.Cos(rightDir));
            if (Projection.WorldToScreen(rightEnd, out var rightScreen, out _))
                drawList.AddLine(originScreen, rightScreen, RingColour, Plugin.Config.Thickness);

            // Arc segments
            for (int i = 0; i < numSegments; i++)
            {
                var a1 = rotation - halfAngle + (float)i / numSegments * 2 * halfAngle;
                var a2 = rotation - halfAngle + (float)(i + 1) / numSegments * 2 * halfAngle;

                var p1w = new Vector3(origin.X + range * MathF.Sin(a1), origin.Y, origin.Z + range * MathF.Cos(a1));
                var p2w = new Vector3(origin.X + range * MathF.Sin(a2), origin.Y, origin.Z + range * MathF.Cos(a2));

                if (!Projection.WorldToScreen(p1w, out var p1s, out _)) continue;
                if (!Projection.WorldToScreen(p2w, out var p2s, out _)) continue;

                drawList.AddLine(p1s, p2s, RingColour, Plugin.Config.Thickness);
            }
        }
    }
}
