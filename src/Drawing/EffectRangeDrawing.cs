using ActionEffectRangeReborn.Actions;
using ActionEffectRangeReborn.Actions.Data;
using ActionEffectRangeReborn.Actions.EffectRange;
using ActionEffectRangeReborn.Actions.Enums;
using ActionEffectRangeReborn.Drawing.Types;
using ActionEffectRangeReborn.Helpers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ActionEffectRangeReborn.Drawing;

public static class EffectRangeDrawing
{
    private static readonly List<DrawData> _drawQueue = new();

    // The hover preview is a single, short lived drawing. It is re-created every frame while
    // the mouse hovers an action in the settings, so it only needs to survive until the next
    // frame (with a little margin for frame time spikes).
    private static DrawData? _hoverPreview;
    private static DateTime _hoverPreviewTime;
    private static uint _hoverPreviewActionId;
    private static EffectRangeData? _hoverPreviewData;
    private const float HoverPreviewLifetime = 0.1f;

    public static void Reset()
    {
        _drawQueue.Clear();
        _hoverPreview = null;
    }

    public static void OnDraw()
    {
        if (!Plugin.Enabled)
        {
            // Hooks may remain active while drawing is disabled. Do not let their queue grow or
            // show stale areas when the plugin is enabled again.
            Reset();
            return;
        }

        if (!Game.IsPlayerLoaded)
        {
            Reset();
            return;
        }

        // Preview the size of the action currently hovered on the hotbar (or in the action
        // detail tooltip). Non-action hotbar entries are ignored.
        if (Plugin.Config.PreviewOnHover)
            UpdateHoverPreviewFromGameUi();

        // Cleanup expired
        for (int i = _drawQueue.Count - 1; i >= 0; i--)
        {
            var data = _drawQueue[i];

            if (data.IsCastPreview && Plugin.Config.DrawWhenCastingUntilCastEnd)
            {
                // Hold the preview through the whole primary cast, then remove it immediately -
                // including cancellation or starting a different cast.
                if (ActionManagerHelper.IsCasting
                    && ActionManagerHelper.CastingActionId == data.CastActionId)
                    continue;

                _drawQueue.RemoveAt(i);
                continue;
            }

            if (data.ElapsedSeconds > data.LifetimeSeconds + Plugin.Config.DrawDelay)
                _drawQueue.RemoveAt(i);
        }

        // Remove areas whose effect ended early (the status effect on the caster is gone).
        // That happens when the area is replaced by a new cast, when the caster dies or when
        // the effect is dispelled - the duration from the action sheet would be too long then.
        for (int i = _drawQueue.Count - 1; i >= 0; i--)
        {
            var data = _drawQueue[i];
            if (data.BoundStatusIds == null || data.BoundStatusIds.Length == 0) continue;

            if (StatusEffectWatcher.HasStatus(data.BoundStatusIds))
            {
                // The effect is still active - remember that we saw it, so the area can be
                // removed later as soon as the status disappears.
                data.BoundStatusSeen = true;
                continue;
            }

            if (!data.BoundStatusSeen) continue;

            Plugin.LogAoEDebug($"[EffectRangeDrawing] REMOVED: Action={data.ActionId} - the bound status effect ended (area lived {data.ElapsedSeconds:F1}s)");
            _drawQueue.RemoveAt(i);
        }

        var hasHoverPreview = _hoverPreview != null
            && (DateTime.Now - _hoverPreviewTime).TotalSeconds < HoverPreviewLifetime;
        if (!hasHoverPreview)
        {
            _hoverPreview = null;
            _hoverPreviewData = null;
            _hoverPreviewActionId = 0;
        }
        if (_drawQueue.Count == 0 && !hasHoverPreview) return;

        // Use overlay window approach (like original FFXIVActionEffectRange)
        // This ensures drawing renders on top of the game, not behind it
        ImGui.SetNextWindowSize(ImGui.GetMainViewport().Size);
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGuiHelpers.SetNextWindowPosRelativeMainViewport(Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);

        var begun = false;
        try
        {
            // The flag is set right after Begin(), no matter what it returns: a Begin() that
            // returns false still sits on the ImGui window stack and needs its End().
            ImGui.Begin("EffectRangeOverlay",
                ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoBringToFrontOnFocus
                | ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoDocking
                | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoInputs);
            begun = true;

            {
                var drawList = ImGui.GetWindowDrawList();
                drawList.Flags &= ~ImDrawListFlags.AntiAliasedFill;

                foreach (var data in _drawQueue)
                {
                    if (data.ElapsedSeconds < Plugin.Config.DrawDelay) continue;
                    data.Draw(drawList);
                }

                if (hasHoverPreview)
                {
                    _hoverPreview!.Draw(drawList);
                }
                else
                {
                    _hoverPreview = null;
                    _hoverPreviewData = null;
                    _hoverPreviewActionId = 0;
                }
            }
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "[EffectRangeDrawing] Draw error");
        }
        finally
        {
            // Begin() always has to be paired with End() - even when it returns false.
            // Otherwise the ImGui window stack gets corrupted.
            if (begun) ImGui.End();
            ImGui.PopStyleVar();
        }
    }

    public static void AddEffectRange(EffectRangeData data, Vector3 origin, Vector3 target, float rotation,
        bool isCastPreview = false, uint castActionId = 0, float? targetRotation = null)
    {
        // Central guard: no hook or preview path may bypass the blacklist or the master switch.
        if (data == null || !Plugin.Enabled || ActionData.IsActionBlacklisted(data.ActionId)) return;

        var isHarmful = EffectRangeDataManager.IsHarmfulAction(data) && Plugin.Config.DrawHarmful;
        var isBeneficial = EffectRangeDataManager.IsBeneficialAction(data) && Plugin.Config.DrawBeneficial;
        if (!isCastPreview && !isHarmful && !isBeneficial) return;

        // A Both action uses whichever channel is actually enabled. Previously it could be red
        // even when only beneficial drawing was enabled.
        uint ringColour = isCastPreview
            ? DrawingUtils.ColorToUint(Plugin.Config.DrawWhenCastingColour)
            : isHarmful
                ? DrawingUtils.ColorToUint(Plugin.Config.HarmfulColour)
                : DrawingUtils.ColorToUint(Plugin.Config.BeneficialColour);
        uint fillColour = Plugin.Config.Filled
            ? (ringColour & 0x00FFFFFF) | ((uint)(Plugin.Config.FillAlpha * 255) << 24)
            : 0u;

        // The real effect replaces its matching preview instead of overlapping it for the
        // remainder of the preview lifetime.
        if (!isCastPreview)
        {
            _drawQueue.RemoveAll(d => d.IsCastPreview
                && (d.ActionId == data.ActionId || ActionData.AreRelatedPlayerTriggeredActions(d.ActionId, data.ActionId)));
        }

        var drawData = CreateDrawData(data, origin, target, rotation, targetRotation,
            ringColour, fillColour,
            out var drawRotation, out var coneAngle, out var lineWidth);

        if (drawData != null)
        {
            drawData.ActionId = data.ActionId;
            drawData.IsCastPreview = isCastPreview;
            drawData.CastActionId = isCastPreview
                ? (castActionId != 0 ? castActionId : data.ActionId)
                : 0;

            // Repeated native entry points may report the same cast. Replace its preview rather
            // than stacking identical shapes or resetting unrelated previews.
            if (isCastPreview)
            {
                _drawQueue.RemoveAll(d => d.IsCastPreview
                    && d.CastActionId == drawData.CastActionId && d.ActionId == data.ActionId);
            }

            // Actions with a long lasting effect keep their area visible for the duration of the
            // effect (e.g. Liturgy of the Bell for 20s) instead of the configured persist time.
            // The duration can be customised per action in the config UI.
            if (ActionData.TryGetEffectDuration(data.ActionId, out var duration))
            {
                drawData.PersistSeconds = duration;
                Plugin.LogAoEDebug($"[EffectRangeDrawing] Duration: Action={data.ActionId} keeps its area for {duration:F0}s");
            }

            // Using the action again replaces the previous area - otherwise the old one
            // would still be visible after the effect has been replaced.
            if (ActionData.HasEffectLifetime(data.ActionId))
                _drawQueue.RemoveAll(d => d.ActionId == data.ActionId);

            // Bind the area to the status effect of the caster - that way the area disappears
            // as soon as the effect really ends (replaced, dispelled, caster died, ...).
            if (ActionData.TryGetEffectStatusName(data.ActionId, out var statusName))
            {
                var statusIds = StatusEffectWatcher.ResolveStatusIds(statusName);
                if (statusIds.Length > 0)
                {
                    drawData.BoundStatusIds = statusIds;
                    Plugin.LogAoEDebug($"[EffectRangeDrawing] Status: Action={data.ActionId} is bound to '{statusName}' ({string.Join(", ", statusIds)})");
                }
                else
                {
                    Plugin.LogAoEDebug($"[EffectRangeDrawing] Status: Action={data.ActionId} - no status named '{statusName}' found, the area only uses the duration");
                }
            }

            _drawQueue.Add(drawData);
            Plugin.LogAoEDebug($"[EffectRangeDrawing] QUEUED: Action={data.ActionId}, Kind={data.Kind}, Origin={origin}, Target={target}, Rot={drawRotation:F3}, Range={data.EffectRange}, Angle={coneAngle:F3}cycles ({coneAngle*360:F1}°), Width={lineWidth:F2}, Persist={drawData.LifetimeSeconds:F1}s, QueueSize={_drawQueue.Count}");
        }
        else
        {
            Plugin.LogAoEDebug($"[EffectRangeDrawing] NO_DRAW: Action={data.ActionId}, Kind={data.Kind} (not handled)");
        }
    }

    private static uint _lastHoveredActionId;
    private static bool _lastTooltipShown;

    /// <summary>
    /// Keeps the hover preview alive while the game's action detail tooltip is shown. The
    /// HoveredAction values are only updated by the game's hover events and can stay at their
    /// last value, so the visible tooltip is used as the authoritative "still hovering" signal.
    /// </summary>
    private static unsafe void UpdateHoverPreviewFromGameUi()
    {
        var hovered = Plugin.GameGui.HoveredAction;
        var hoveredId = hovered.ActionId;
        if (hoveredId == 0 || !ActionData.GetActionRow(hoveredId).HasValue)
            hoveredId = hovered.BaseActionId;

        var tooltipShown = IsActionTooltipShown();
        if (hoveredId != _lastHoveredActionId)
        {
            Plugin.LogDebug($"[HoverPreview] HoveredAction changed: action={hovered.ActionId}, " +
                $"base={hovered.BaseActionId}, kind={hovered.DetailKind}, tooltip={tooltipShown}");
            _lastHoveredActionId = hoveredId;
        }
        if (tooltipShown != _lastTooltipShown)
        {
            Plugin.LogDebug($"[HoverPreview] Action tooltip visible: {tooltipShown}");
            _lastTooltipShown = tooltipShown;
        }

        if (tooltipShown && hoveredId > 0)
            SetHoverPreview(hoveredId);
    }

    private static unsafe bool IsActionTooltipShown()
    {
        var stage = FFXIVClientStructs.FFXIV.Component.GUI.AtkStage.Instance();
        if (stage == null) return false;

        var tooltip = &stage->TooltipManager;
        var type = (FFXIVClientStructs.FFXIV.Component.GUI.AtkTooltipType)tooltip->TooltipType;
        if ((type & FFXIVClientStructs.FFXIV.Component.GUI.AtkTooltipType.Action) == 0)
            return false;

        // The ActionDetail tooltip is managed interface [2] of the tooltip manager (see
        // FFXIVClientStructs AtkTooltipManager._managedInterfaces). The field itself is internal,
        // so the documented layout (0x28 + index * 8) is read directly. Checking the addon's
        // visibility is reliable, unlike HoveredAction/TooltipType which keep their last value.
        var managed = (FFXIVClientStructs.FFXIV.Component.GUI.AtkManagedInterface**)
            ((byte*)tooltip + 0x28);
        var actionDetail = managed[2];
        if (actionDetail == null) return false;

        var unit = actionDetail->GetManagedUnitBase();
        return unit != null && unit->IsVisible;
    }

    /// <summary>
    /// Shows a short lived size preview of an action at the player position. Called by the
    /// settings UI while the mouse hovers an action (only when the option is enabled).
    /// </summary>
    public static void SetHoverPreview(uint actionId)
    {
        _hoverPreview = null;
        if (!Plugin.Config.PreviewOnHover) return;

        var player = Plugin.ObjectTable.LocalPlayer;
        if (player == null) return;

        // The action data only changes with the hovered action, not with every frame.
        if (actionId != _hoverPreviewActionId || _hoverPreviewData == null)
        {
            _hoverPreviewActionId = actionId;
            _hoverPreviewData = EffectRangeDataManager.NewData(actionId);
            if (_hoverPreviewData != null)
                _hoverPreviewData = EffectRangeDataManager.CustomiseEffectRangeData(_hoverPreviewData);
        }

        var data = _hoverPreviewData;
        if (data == null || data.Kind == EffectRangeData.AoEKind.None) return;

        var origin = player.Position;
        var ringColour = DrawingUtils.ColorToUint(Plugin.Config.DrawWhenCastingColour);
        var fillColour = Plugin.Config.Filled
            ? (ringColour & 0x00FFFFFF) | ((uint)(Plugin.Config.FillAlpha * 255) << 24)
            : 0u;

        // With a target, target-centred shapes are previewed at the target and directional
        // shapes point at it. Without a target everything stays on the player (facing).
        var targetPos = origin;
        var targetRotation = player.Rotation;
        var target = player.TargetObject;
        if (target != null && data.Kind is EffectRangeData.AoEKind.EnemyCenteredCircle
                or EffectRangeData.AoEKind.EnemyCenteredDonut
                or EffectRangeData.AoEKind.Cross
                or EffectRangeData.AoEKind.DirectionalCone
                or EffectRangeData.AoEKind.DirectionalLine
                or EffectRangeData.AoEKind.BidirectedLine)
        {
            targetPos = target.Position;
            targetRotation = target.Rotation;

            // The hover target is an actor, not a ground point: keep the preview on the floor.
            if (data.Kind is EffectRangeData.AoEKind.EnemyCenteredCircle
                or EffectRangeData.AoEKind.EnemyCenteredDonut
                or EffectRangeData.AoEKind.Cross)
                targetPos = new Vector3(targetPos.X, origin.Y, targetPos.Z);
        }

        _hoverPreview = CreateDrawData(data, origin, targetPos, player.Rotation, targetRotation,
            ringColour, fillColour, out _, out _, out _);
        _hoverPreviewTime = DateTime.Now;
    }

    /// <summary>
    /// Builds the draw data of one effect. The derived geometry values are returned for the
    /// debug log of the real drawing.
    /// </summary>
    private static DrawData? CreateDrawData(EffectRangeData data, Vector3 origin, Vector3 target,
        float rotation, float? targetRotation, uint ringColour, uint fillColour,
        out float drawRotation, out float coneAngle, out float lineWidth)
    {
        // Directional shapes point at the cast target. The character facing is only a fallback -
        // the facing does not necessarily match the direction of the effect.
        drawRotation = rotation;
        if (data.Kind is EffectRangeData.AoEKind.DirectionalCone
                      or EffectRangeData.AoEKind.DirectionalLine
                      or EffectRangeData.AoEKind.Cross)
        {
            var toTarget = target - origin;
            toTarget.Y = 0;
            if (toTarget.LengthSquared() > 0.25f) // at least 0.5y apart
                drawRotation = MathF.Atan2(toTarget.X, toTarget.Z);
        }

        coneAngle = GetConeAngle(data);
        var coneRotation = drawRotation + GetConeRotationOffset(data);
        lineWidth = GetLineWidth(data);

        // Circles, donuts and crosses are projected onto the ground. The position of an enemy
        // can be well above the floor (large hitbox, flying target, ...), so its Y must not be
        // used for the drawing - otherwise the area hovers in the air. Ground-targeted actions
        // are the exception: there the server position already is the ground point.
        var isGroundShape = data.Kind is EffectRangeData.AoEKind.EnemyCenteredCircle
            or EffectRangeData.AoEKind.EnemyCenteredDonut
            or EffectRangeData.AoEKind.Cross;
        var drawTarget = isGroundShape && !data.IsGTAction
            ? new Vector3(target.X, origin.Y, target.Z)
            : target;

        return data.Kind switch
        {
            EffectRangeData.AoEKind.EnemyCenteredCircle
                => new CircleAoEDrawData(drawTarget, GetCircleRadius(data), ringColour, fillColour),

            EffectRangeData.AoEKind.SelfCenteredCircle
                => new CircleAoEDrawData(origin, GetCircleRadius(data), ringColour, fillColour),

            EffectRangeData.AoEKind.EnemyCenteredDonut
                => new DonutAoEDrawData(drawTarget, GetCircleRadius(data), GetDonutInnerRadius(data), ringColour, fillColour),

            EffectRangeData.AoEKind.SelfCenteredDonut
                => new DonutAoEDrawData(origin, GetCircleRadius(data), GetDonutInnerRadius(data), ringColour, fillColour),

            EffectRangeData.AoEKind.Cross
                => new CrossAoEDrawData(drawTarget, data.EffectRange, GetCrossWidth(data),
                    (targetRotation ?? drawRotation) + GetCrossRotationOffset(data), ringColour, fillColour),

            EffectRangeData.AoEKind.DirectionalCone
                => new WorldSpaceConeDrawData(GetConeRadius(data), coneAngle, 2f,
                    coneRotation, false, origin, ringColour, fillColour),

            EffectRangeData.AoEKind.DirectionalLine
                => new WorldSpaceConeDrawData(GetLineLength(data, origin, target), 0f, lineWidth,
                    coneRotation, true, origin, ringColour, fillColour),

            EffectRangeData.AoEKind.BidirectedLine
                => new BidirectedLineDrawData(origin, coneRotation, data.EffectRange / 2f,
                    lineWidth, ringColour, fillColour),

            _ => null
        };
    }

    /// <summary>
    /// Radius of a circle AoE. The original plugin derives it from EffectRange + XAxisModifier,
    /// because XAxisModifier describes the width of the hitbox which adds to the radius for
    /// circle shaped effects.
    /// </summary>
    private static float GetCircleRadius(EffectRangeData data)
        => data.EffectRange + data.XAxisModifier;

    private static float GetDonutInnerRadius(EffectRangeData data)
        => data is DonutEffectRangeData donut ? donut.InnerRadius : 0f;

    /// <summary>Width of a cross arm, stored in XAxisModifier (6y for Southern Cross).</summary>
    private static float GetCrossWidth(EffectRangeData data)
        => data.XAxisModifier > 0 ? data.XAxisModifier : 2f;

    /// <summary>
    /// Length of a line AoE. The original plugin adds 0.5y to EffectRange, because the effect
    /// range in the action data is slightly shorter than the actual hitbox.
    /// </summary>
    private static float GetLineLength(EffectRangeData data, Vector3 origin, Vector3 target)
    {
        if ((ActionAoEType)data.CastType == ActionAoEType.DashAoE)
        {
            // A dash ends at its target rather than extending by the sheet's ordinary line
            // length. Keep the normal fallback if no usable target was resolved.
            var toTarget = target - origin;
            toTarget.Y = 0f;
            if (toTarget.LengthSquared() > 0.25f)
                return toTarget.Length();
        }

        return data.EffectRange + 0.5f;
    }

    /// <summary>
    /// Radius of a cone AoE. Same 0.5y fudge factor as for lines.
    /// </summary>
    private static float GetConeRadius(EffectRangeData data)
        => data.EffectRange + 0.5f;

    /// <summary>
    /// Central angle of a cone AoE in cycles (1 cycle = 360 degrees).
    /// </summary>
    private static float GetConeAngle(EffectRangeData data)
    {
        var angle = data is DirectionalCone cone ? cone.CentralAngleCycles : 0f;

        return angle > 0f ? angle : ActionData.ConeAoEDefaultAngleCycles;
    }

    /// <summary>
    /// Rotation offset (in radians) applied to a cone AoE.
    /// </summary>
    private static float GetConeRotationOffset(EffectRangeData data)
        => data switch
        {
            DirectionalCone dc => dc.RotationOffset,
            DirectionalLine dl => dl.RotationOffset,
            BidirectedLine bl => bl.RotationOffset,
            _ => 0f
        };

    private static float GetCrossRotationOffset(EffectRangeData data)
        => data is CrossEffectRangeData cross ? cross.RotationOffset : 0f;

    /// <summary>
    /// Width of a line AoE - the XAxisModifier of the action holds that value.
    /// </summary>
    private static float GetLineWidth(EffectRangeData data)
        => data.XAxisModifier > 0 ? data.XAxisModifier : 2f;
}
