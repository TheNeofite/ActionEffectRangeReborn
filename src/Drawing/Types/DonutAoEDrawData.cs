using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing.Types;

/// <summary>A world-space ring with a safe inner radius.</summary>
public sealed class DonutAoEDrawData : DrawData
{
    public readonly Vector3 Centre;
    public readonly float OuterRadius;
    public readonly float InnerRadius;

    public DonutAoEDrawData(Vector3 centre, float outerRadius, float innerRadius,
        uint ringColour, uint fillColour)
        : base(ringColour, fillColour)
    {
        Centre = centre;
        OuterRadius = outerRadius;
        InnerRadius = Math.Clamp(innerRadius, 0f, outerRadius);
    }

    public override void Draw(ImDrawListPtr drawList)
    {
        if (OuterRadius <= 0f || InnerRadius >= OuterRadius) return;

        // Circular large-shape handling applies to the outer radius of a donut as well.
        var isLarge = OuterRadius >= Plugin.Config.LargeThreshold;
        if (Plugin.Config.LargeDrawOpt == 1 && isLarge) return;
        var outlineOnly = Plugin.Config.LargeDrawOpt == 2 && isLarge;

        var segments = Math.Max(3, Plugin.Config.NumSegments);
        var outer = new Vector2[segments];
        var inner = new Vector2[segments];
        var outerValid = new bool[segments];
        var innerValid = new bool[segments];

        for (var i = 0; i < segments; i++)
        {
            var angle = i * (2f * MathF.PI / segments);
            var sin = MathF.Sin(angle);
            var cos = MathF.Cos(angle);

            outerValid[i] = Projection.WorldToScreen(new Vector3(
                Centre.X + OuterRadius * sin, Centre.Y, Centre.Z + OuterRadius * cos), out outer[i]);
            innerValid[i] = Projection.WorldToScreen(new Vector3(
                Centre.X + InnerRadius * sin, Centre.Y, Centre.Z + InnerRadius * cos), out inner[i]);
        }

        if (Plugin.Config.Filled && !outlineOnly && FillColour != 0)
        {
            for (var i = 0; i < segments; i++)
            {
                var next = (i + 1) % segments;
                if (!outerValid[i] || !outerValid[next] || !innerValid[i] || !innerValid[next])
                    continue;

                // Each quad is independent, so a partially visible donut never connects two
                // unrelated valid arcs across a part that is behind the camera.
                drawList.AddQuadFilled(outer[i], outer[next], inner[next], inner[i], FillColour);
            }
        }

        if (!Plugin.Config.OuterRing) return;

        DrawRing(drawList, outer, outerValid);
        // A zero inner radius has no separate outline; it is just the centre point.
        if (InnerRadius > 0f)
            DrawRing(drawList, inner, innerValid);
    }

    private void DrawRing(ImDrawListPtr drawList, Vector2[] points, bool[] valid)
    {
        for (var i = 0; i < points.Length; i++)
        {
            var next = (i + 1) % points.Length;
            if (!valid[i] || !valid[next]) continue;
            drawList.AddLine(points[i], points[next], RingColour, Plugin.Config.Thickness);
        }
    }
}
