using ActionEffectRangeReborn.Actions.Data;
using ActionEffectRangeReborn.Actions.EffectRange;
using ActionEffectRangeReborn.Actions.Enums;
using ActionEffectRangeReborn.Drawing;
using ActionEffectRangeReborn.Helpers;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ActionEffectRangeReborn.Actions;

internal static unsafe class ActionWatcher
{
    private static Hook<ActionManager.Delegates.UseAction>? _useActionHook;
    private static Hook<ActionManager.Delegates.UseActionLocation>? _useActionLocationHook;

    public static void Enable()
    {
        if (_useActionHook != null) return;

        try
        {
            _useActionHook = Plugin.InteropProvider.HookFromAddress<ActionManager.Delegates.UseAction>(
                ActionManagerHelper.AddressUseAction, UseActionDetour);
            _useActionHook.Enable();
            Plugin.PluginLog.Information("[ActionWatcher] UseAction hook enabled");

            _useActionLocationHook = Plugin.InteropProvider.HookFromAddress<ActionManager.Delegates.UseActionLocation>(
                ActionManagerHelper.AddressUseActionLocation, UseActionLocationDetour);
            _useActionLocationHook.Enable();
            Plugin.PluginLog.Information("[ActionWatcher] UseActionLocation hook enabled");
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "[ActionWatcher] Failed to enable UseAction/UseActionLocation hooks");
        }

        Plugin.PluginLog.Information("[ActionWatcher] Initialization complete");
    }

    public static void Disable()
    {
        _useActionHook?.Disable();
        _useActionLocationHook?.Disable();
    }

    public static void Dispose()
    {
        Disable();
        _useActionHook?.Dispose();
        _useActionLocationHook?.Dispose();
        _useActionHook = null;
        _useActionLocationHook = null;
    }

    private static bool UseActionDetour(ActionManager* actionManager, ActionType actionType, uint actionId,
        ulong targetObjectId, uint extraParam, ActionManager.UseActionMode useType, uint comboRouteId, bool* outOptAreaTargeted)
    {
        var previousSeq = ActionManagerHelper.CurrentSeq;
        var ret = _useActionHook!.Original(actionManager, actionType, actionId, targetObjectId, extraParam, useType, comboRouteId, outOptAreaTargeted);
        var currentSeq = ActionManagerHelper.CurrentSeq;
        var enteredAreaTargeting = outOptAreaTargeted != null && *outOptAreaTargeted;
        var startedNewAction = ret && !enteredAreaTargeting && currentSeq > 0 && currentSeq != previousSeq;

        try
        {
            Plugin.LogDebug($"[ActionWatcher] UseAction: Action={actionId}, Type={actionType}, Target={targetObjectId:X}, UseType={useType}, Ret={ret}, PreviousSeq={previousSeq}, CurrentSeq={currentSeq}");

            if (startedNewAction)
                DrawCastingPreview((byte)actionType);

            var shouldProcess = ShouldProcessAction((byte)actionType, actionId)
                && ShouldDrawForActionCategory(ActionData.GetActionCategory(actionId));
            if (startedNewAction && shouldProcess)
            {
                var seq = currentSeq;
                var player = Plugin.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    // Resolve the position of the cast target - directional AoEs point at it.
                    var targetPos = player.Position;
                    if (targetObjectId != 0 && targetObjectId != Game.InvalidGameObjectId)
                    {
                        if (targetObjectId == player.GameObjectId)
                        {
                            targetPos = player.Position;
                        }
                        else
                        {
                            var target = Plugin.ObjectTable.SearchById(targetObjectId);
                            if (target != null) targetPos = target.Position;
                        }
                    }

                    ActionManagerHelper.RecordCastSnapshot(new SeqSnapshot(
                        seq, actionId, player.Position, targetPos, player.Rotation, DateTime.Now));
                    Plugin.LogDebug($"[ActionWatcher] UseAction RecordCastSnapshot: Action={actionId}, Seq={seq}, Pos={player.Position}, Rot={player.Rotation:F3}, TargetPos={targetPos}");
                }
            }
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "[ActionWatcher] UseActionDetour error");
        }

        return ret;
    }

    /// <summary>Adds the preview of the cast that has just started, including mapped effects.</summary>
    private static void DrawCastingPreview(byte actionType)
    {
        if (!Plugin.Config.DrawWhenCasting || !ActionManagerHelper.IsCasting) return;

        var castActionId = ActionManagerHelper.CastingActionId;
        if (!ShouldProcessAction(actionType, castActionId)) return;

        var actionIdsToDraw = new List<uint> { castActionId };
        if (ActionData.TryGetActionWithAdditionalEffects(castActionId, out var additionals))
            actionIdsToDraw.AddRange(additionals);

        var rotation = ActionManagerHelper.CastRotation;
        var player = Plugin.ObjectTable.LocalPlayer;
        if (player == null) return;

        foreach (var a in actionIdsToDraw)
        {
            if (ActionData.IsActionBlacklisted(a)) continue;

            var erdata = EffectRangeDataManager.NewData(a);
            if (erdata == null) continue;

            erdata = EffectRangeDataManager.CustomiseEffectRangeData(erdata);
            if (!CheckShouldDrawPostCustomisation(erdata)) continue;

            if (erdata.IsGTAction)
            {
                var targetPos = ActionManagerHelper.CastTargetPosition;
                Plugin.LogDebug($"[ActionWatcher] DrawWhenCasting: GT Action={a}, TargetPos={targetPos}");
                EffectRangeDrawing.AddEffectRange(erdata, player.Position, targetPos, rotation,
                    isCastPreview: true, castActionId: castActionId);
                continue;
            }

            var target = GetTargetObject(ActionManagerHelper.CastTargetObjectId, player);
            // Point-blank circles do not need an entity target at all.
            if (target == null && erdata.Kind == EffectRangeData.AoEKind.SelfCenteredCircle)
                target = player;
            if (target == null) continue;

            Plugin.LogDebug($"[ActionWatcher] DrawWhenCasting: Action={a}, Target={target.Position}");
            EffectRangeDrawing.AddEffectRange(erdata, player.Position, target.Position, rotation,
                isCastPreview: true, castActionId: castActionId, targetRotation: target.Rotation);
        }
    }

    private static bool UseActionLocationDetour(ActionManager* actionManager, ActionType actionType, uint actionId,
        ulong targetObjectId, Vector3* locationPtr, uint extraParam, byte a7)
    {
        var previousSeq = ActionManagerHelper.CurrentSeq;
        var ret = _useActionLocationHook!.Original(actionManager, actionType, actionId, targetObjectId, locationPtr, extraParam, a7);
        var seq = ActionManagerHelper.CurrentSeq;
        var startedNewAction = ret && seq > 0 && seq != previousSeq;

        try
        {
            if (!startedNewAction) return ret;

            Plugin.LogDebug($"[ActionWatcher] UseActionLocation: Action={actionId}, Type={actionType}, Seq={seq}");
            DrawCastingPreview((byte)actionType);

            if (!ShouldProcessAction((byte)actionType, actionId))
                return ret;

            var actionCategory = ActionData.GetActionCategory(actionId);
            if (!ShouldDrawForActionCategory(actionCategory))
            {
                Plugin.LogDebug($"[ActionWatcher] UseActionLocation: Skip action#{actionId} - category {actionCategory} not drawn");
                return ret;
            }

            var player = Plugin.ObjectTable.LocalPlayer;
            if (player != null && seq > 0)
            {
                // Ground targeted actions use the location they were cast at as their target.
                var targetPos = locationPtr != null ? *locationPtr : player.Position;

                ActionManagerHelper.RecordCastSnapshot(new SeqSnapshot(
                    seq, actionId, player.Position, targetPos, player.Rotation, DateTime.Now));
            }
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "[ActionWatcher] UseActionLocationDetour error");
        }

        return ret;
    }

    private static IGameObject? GetTargetObject(ulong targetObjectId, IGameObject player)
    {
        if (targetObjectId == 0 || targetObjectId == Game.InvalidGameObjectId)
            return null;

        if (targetObjectId == player.GameObjectId)
            return player;

        return Plugin.ObjectTable.SearchById(targetObjectId);
    }

    #region Checks (mirrored from original)

    private static bool ShouldProcessAction(byte actionType, uint actionId)
    {
        if (!Game.IsPlayerLoaded) return false;
        if (!ShouldProcessActionType(actionType) || !ShouldProcessAction(actionId)) return false;
        return true;
    }

    private static bool ShouldProcessActionType(uint actionType)
        => actionType == 0x1 || actionType == 0xE; // PvE / PvP

    private static bool ShouldProcessAction(uint actionId)
        => !ActionData.IsActionBlacklisted(actionId);

    private static bool ShouldDrawForActionCategory(ActionCategory actionCategory)
        => ActionData.IsCombatActionCategory(actionCategory)
        || Plugin.Config.DrawEx && ActionData.IsSpecialOrArtilleryActionCategory(actionCategory);

    private static bool CheckShouldDrawPostCustomisation(EffectRangeData data)
    {
        if (ActionData.IsActionBlacklisted(data.ActionId)) return false;
        if (data.EffectRange == 0 && !data.IsGTAction) return false;
        if (!ShouldDrawForActionCategory(data.Category)) return false;
        if (!EffectRangeDataManager.ShouldDrawForHarmfulness(data)) return false;
        if (data.IsGTAction && !Plugin.Config.DrawGT) return false;

        return true;
    }

    #endregion
}