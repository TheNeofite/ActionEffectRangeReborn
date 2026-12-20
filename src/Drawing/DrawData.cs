using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing;

public abstract class DrawData
{
    public readonly uint RingColour;
    public readonly uint FillColour;
    private readonly DateTime _createTime = DateTime.Now;
    public float ElapsedSeconds => (float)(DateTime.Now - _createTime).TotalSeconds;

    /// <summary>
    /// Lifetime of this drawing in seconds. A value of -1 (or lower) means that the configured
    /// persist time is used. Actions with a long lasting effect (e.g. Liturgy of the Bell) set
    /// their own duration, so the area stays visible as long as the effect does.
    /// </summary>
    public float PersistSeconds { get; set; } = -1f;

    /// <summary>
    /// The action this drawing belongs to - used to replace an area when the same action is
    /// used again (e.g. Asylum or Liturgy of the Bell).
    /// </summary>
    public uint ActionId { get; set; }

    /// <summary>
    /// The primary cast that produced this drawing. For ordinary effects this is zero; for a
    /// preview of an additional effect it differs from <see cref="ActionId"/>.
    /// </summary>
    public uint CastActionId { get; set; }

    /// <summary>
    /// Status effects that belong to this drawing. As long as one of them is active on the
    /// caster, the area is drawn. When the status is gone, the area is removed - that way the
    /// area disappears as soon as the effect really ends.
    /// </summary>
    public uint[]? BoundStatusIds { get; set; }

    /// <summary>
    /// Set as soon as the bound status effect was seen on the caster. Only then the area can be
    /// removed early - otherwise the area would disappear before the status was even applied.
    /// </summary>
    public bool BoundStatusSeen { get; set; }

    /// <summary>
    /// True for the preview that is drawn while an action is being cast. Those drawings can
    /// stay visible until the cast ends (config "Draw until casting ends").
    /// </summary>
    public bool IsCastPreview { get; set; }

    /// <summary>
    /// Effective lifetime of this drawing in seconds (without the draw delay).
    /// </summary>
    public float LifetimeSeconds => PersistSeconds > 0f ? PersistSeconds : Plugin.Config.PersistSeconds;

    public DrawData(uint ringColour, uint fillColour)
    {
        RingColour = ringColour;
        FillColour = fillColour;
    }

    public abstract void Draw(ImDrawListPtr drawList);

    // ========== Math Helpers ==========

    protected static (Vector3 P1, Vector3 P2, Vector3 P3, Vector3 P4)
        CalcRectCornersWorldPos(Vector3 nearEnd, Vector3 farEnd, Vector3 direction, float halfWidth)
    {
        var perp = Vector3.Normalize(new Vector3(direction.Z, 0, -direction.X)) * halfWidth;
        return (
            perp + nearEnd,
            perp + farEnd,
            -perp + farEnd,
            -perp + nearEnd
        );
    }

    // ========== Draw Components ==========

    protected void DrawRect(ImDrawListPtr drawList, float width,
        Vector3 nearEnd, Vector3 farEnd, Vector3 direction)
    {
        var halfWidth = width / 2f;
        var (p1, p2, p3, p4) = CalcRectCornersWorldPos(nearEnd, farEnd, direction, halfWidth);

        // Only points behind the camera are unusable - their projected coordinates would be
        // mirrored. Points that are merely off-screen keep valid coordinates and are clipped
        // by ImGui, so a long line does not disappear when its far end leaves the viewport.
        if (!Projection.WorldToScreen(p1, out var s1, out _)) return;
        if (!Projection.WorldToScreen(p2, out var s2, out _)) return;
        if (!Projection.WorldToScreen(p3, out var s3, out _)) return;
        if (!Projection.WorldToScreen(p4, out var s4, out _)) return;

        if (Plugin.Config.Filled && FillColour != 0)
            drawList.AddQuadFilled(s1, s2, s3, s4, FillColour);
        if (Plugin.Config.OuterRing)
            drawList.AddQuad(s1, s2, s3, s4, RingColour, Plugin.Config.Thickness);
    }
}