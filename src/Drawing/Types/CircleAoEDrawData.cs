using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing.Types;

public class CircleAoEDrawData : DrawData
{
    public readonly Vector3 Centre;
    public readonly float Radius;

    public CircleAoEDrawData(Vector3 centre, float radius, uint ringColour, uint fillColour)
        : base(ringColour, fillColour)
    {
        Centre = centre;
        Radius = radius;
    }

    public override void Draw(ImDrawListPtr drawList)
    {
        // LargeDrawOpt: 0 = draw normally, 1 = do not draw, 2 = outline only
        var isLarge = Radius >= Plugin.Config.LargeThreshold;
        if (Plugin.Config.LargeDrawOpt == 1 && isLarge) return;
        var outlineOnly = Plugin.Config.LargeDrawOpt == 2 && isLarge;

        // Game data provides ground-level positions, no Y offset needed
        var groundY = Centre.Y;

        var segments = Math.Max(3, Plugin.Config.NumSegments);
        var points = new Vector2[segments];
        var valid = new bool[segments];
        var validCount = 0;

        for (int i = 0; i < segments; i++)
        {
            var angle = i * (2 * MathF.PI / segments);
            var worldPos = new Vector3(
                Centre.X + Radius * MathF.Sin(angle),
                groundY,
                Centre.Z + Radius * MathF.Cos(angle));

            // Points behind the camera cannot be projected (their coordinates would be
            // mirrored). Points that are merely off-screen are perfectly valid and are
            // clipped by ImGui later on - dropping them would cut the circle off.
            if (Projection.WorldToScreen(worldPos, out var screenPos, out var pCoordsRaw)
                && pCoordsRaw.Z >= 0)
            {
                points[i] = screenPos;
                valid[i] = true;
                validCount++;
            }
        }

        if (validCount == 0) return;

        // A valid arc may wrap around index zero. Start immediately after an invalid point so
        // the outline follows that arc instead of connecting its two ends across the screen.
        var startValid = 0;
        if (validCount < segments)
        {
            for (int i = 0; i < segments; i++)
            {
                if (valid[i] && !valid[(i + segments - 1) % segments])
                {
                    startValid = i;
                    break;
                }
            }
        }

        // ========== Fill ==========
        if (Plugin.Config.Filled && !outlineOnly)
        {
            if (validCount == segments)
            {
                // Whole circle projectable - a convex fill is exact and cheapest.
                for (int i = 0; i < segments; i++)
                    drawList.PathLineTo(points[i]);
                drawList.PathFillConvex(FillColour);
                drawList.PathClear();
            }
            else if (Projection.WorldToScreen(Centre, out var centreScreen, out _))
            {
                // Part of the circle is behind the camera: a convex fill would produce a broken
                // shape, so fan the triangles from the centre instead.
                for (int i = 0; i < segments; i++)
                {
                    var next = (i + 1) % segments;
                    if (!valid[i] || !valid[next]) continue;
                    drawList.AddTriangleFilled(centreScreen, points[i], points[next], FillColour);
                }
            }
        }

        // ========== Outline ==========
        if (Plugin.Config.OuterRing)
        {
            if (validCount == segments)
            {
                for (int i = 0; i < segments; i++)
                    drawList.PathLineTo(points[i]);
                drawList.PathStroke(RingColour, ImDrawFlags.Closed, Plugin.Config.Thickness);
            }
            else
            {
                // Stop at the first missing point; the valid arc can include last -> 0.
                for (int n = 0; n < segments; n++)
                {
                    var i = (startValid + n) % segments;
                    if (!valid[i]) break;
                    drawList.PathLineTo(points[i]);
                }
                drawList.PathStroke(RingColour, ImDrawFlags.None, Plugin.Config.Thickness);
            }
            drawList.PathClear();
        }
    }
}
