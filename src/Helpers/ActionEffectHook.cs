using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using ActionEffectRangeReborn.Actions;
using ActionEffectRangeReborn.Actions.EffectRange;
using ActionEffectRangeReborn.Actions.Data;
using ActionEffectRangeReborn.Drawing;
using System;
using System.Numerics;

namespace ActionEffectRangeReborn.Helpers;

internal unsafe static class ActionEffectHook
{
    private static Hook<ActionEffectHandler.Delegates.Receive>? _hook;
    private static uint _localPlayerEntityId = 0;

    public static void Initialize()
    {
        if (_hook != null) return;

        try
        {
            _hook = Plugin.InteropProvider.HookFromAddress<ActionEffectHandler.Delegates.Receive>(
                ActionEffectHandler.MemberFunctionPointers.Receive, ReceiveDetour);
            _hook.Enable();
            Plugin.PluginLog.Information("[ActionEffectHook] Enabled");
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "[ActionEffectHook] Failed to initialize");
        }
    }

    public static void Dispose()
    {
        _hook?.Dispose();
        _hook = null;
    }

    public static void SetLocalPlayerEntityId(uint entityId)
        => _localPlayerEntityId = entityId;

    private static void ReceiveDetour(
        uint casterEntityId,
        Character* casterPtr,
        Vector3* targetPos,
        ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects,
        FFXIVClientStructs.FFXIV.Client.Game.Object.GameObjectId* targetEntityIds)
    {
        try
        {
            if (header == null)
            {
                _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
                return;
            }

            var actionId = header->ActionId;
            // SourceSequence matches LastUsedActionSequence from ActionManager (NOT GlobalSequence!)
            var sourceSeq = header->SourceSequence;

            Plugin.LogDebug($"[ActionEffectHook] Receive: Caster={casterEntityId:X}, Action={actionId}, SourceSeq={sourceSeq}, LocalPlayer={_localPlayerEntityId:X}");

            // Determine source: player or pet
            bool isPlayerSource = casterEntityId == _localPlayerEntityId;

            // The pet is detected by the entity id of the caster and its ownership. This works
            // for all pets (carbuncle, egi, ACN companion, ...) and for several pets at once.
            IGameObject? petEntity = null;
            bool isPetSource = !isPlayerSource
                && PetWatcher.TryGetOwnedPet(casterEntityId, out petEntity);
            if (isPetSource)
            {
                Plugin.LogDebug($"[ActionEffectHook] Pet source detected: Action={actionId}, PetId={casterEntityId:X}, Name={petEntity!.Name.TextValue}, BaseId={PetWatcher.GetPetBaseId(petEntity)}");
            }

            if (!isPlayerSource && !isPetSource)
            {
                _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
                return;
            }

            // The player also "casts" items and general actions. Their ids are not action ids
            // (they can collide with unrelated action sheet rows), so they are never drawn.
            if (isPlayerSource && ActionWatcher.TryConsumeSuppressedSeq(sourceSeq))
            {
                _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
                return;
            }

            if (!Game.IsPlayerLoaded)
            {
                _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
                return;
            }

            // Get effect range data
            var data = EffectRangeDataManager.NewData(actionId);
            if (data == null)
            {
                _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
                return;
            }

            // Check if we should draw this
            if (!ShouldDraw(data, isPetSource, petEntity))
            {
                _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
                return;
            }

            data = EffectRangeDataManager.CustomiseEffectRangeData(data);
            if (!CheckShouldDrawPostCustomisation(data))
            {
                _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
                return;
            }

            // Get snapshot - try by sourceSeq first, then by actionId for additional effects
            SeqSnapshot snapshot = default;
            bool foundSnapshot = false;

            // Some actions must never be matched against a cached snapshot (persistent effects
            // such as Relentless Rush or Honing Dance) - they always use the current position.
            if (sourceSeq > 0 && !isPetSource && ActionData.ShouldNotUseCachedSeq(actionId))
            {
                Plugin.LogDebug($"[ActionEffectHook] Action={actionId}: cached sequence ignored (NoCachedSeqActions)");
            }
            else if (sourceSeq > 0 && !isPetSource)
            {
                foundSnapshot = ActionManagerHelper.TryGetCastSnapshot(sourceSeq, out snapshot);
                if (foundSnapshot && snapshot.ActionId != actionId
                    && !ActionData.AreRelatedPlayerTriggeredActions(snapshot.ActionId, actionId))
                {
                    // A queued/ground-targeting call can leave LastUsedActionSequence pointing at
                    // the previous action. Never consume that unrelated snapshot.
                    foundSnapshot = false;
                    snapshot = default;
                }

                if (foundSnapshot)
                    Plugin.LogDebug($"[ActionEffectHook] Found snapshot by SourceSeq={sourceSeq} for Action={actionId}");
            }

            // Additional effects have SourceSequence = 0 - find by actionId mapping.
            // Only for the player's own actions: a pet action must never consume the snapshot
            // of the player action that summoned the pet.
            if (!foundSnapshot && sourceSeq == 0 && !isPetSource)
            {
                foundSnapshot = ActionManagerHelper.TryFindSnapshotForAdditionalEffect(actionId, out snapshot);
                if (foundSnapshot)
                {
                    Plugin.LogDebug($"[ActionEffectHook] Found snapshot for additional effect Action={actionId}");
                }
            }

            if (!foundSnapshot)
            {
                Plugin.LogDebug($"[ActionEffectHook] No snapshot found for Action={actionId}, SourceSeq={sourceSeq} - using current position as fallback");
                var fallbackOrigin = isPetSource ? petEntity!.Position : Plugin.ObjectTable.LocalPlayer!.Position;
                var fallbackRot = isPetSource ? petEntity!.Rotation : Plugin.ObjectTable.LocalPlayer!.Rotation;
                snapshot = new SeqSnapshot(0, actionId, fallbackOrigin, fallbackOrigin, fallbackRot, DateTime.Now);
            }

            // Determine origin (caster position at cast time).
            // Pet actions always use the live position of the pet, because the snapshot of the
            // player belongs to the action that summoned the pet.
            var origin = isPetSource ? petEntity!.Position : snapshot.PlayerPosition;
            var rotation = isPetSource ? petEntity!.Rotation : snapshot.PlayerRotation;

            // The action effect header carries the primary target of the action. If the action
            // targeted the caster itself, the effect is centered on the caster (point blank AoE
            // like Holy III, Overpower or Total Eclipse). Otherwise it is centered on / directed
            // towards the target entity (e.g. Rain of Death, Confiteor).
            // This is the same signal the original plugin uses.
            var headerTargetId = header->AnimationTargetId.ObjectId;
            var isSelfTargeted = casterEntityId != 0 && headerTargetId == casterEntityId;

            // The header's AnimationTargetId is the primary target. The first entry in the
            // affected-entity array is not guaranteed to be that target.
            var liveTargetObject = ResolveTargetEntity(headerTargetId);
            var liveTarget = liveTargetObject?.Position;
            var liveTargetRotation = liveTargetObject?.Rotation;

            // Position the server sent along with the effect - only relevant for area targeted
            // (ground targeted) actions.
            Vector3? serverTargetPos = targetPos != null && *targetPos != Vector3.Zero
                ? *targetPos
                : null;

            // Determine target position based on AoE kind
            Vector3 target;

            // The cast-time target position is more accurate than the live one (the target is
            // locked when the action is used, but the effect only arrives when the cast time is
            // over). It is only usable if the target could actually be resolved at cast time -
            // otherwise it is identical to the player's own position.
            var snapshotTarget = snapshot.TargetPosition;
            var snapshotTargetUsable = !isPetSource
                && snapshotTarget != Vector3.Zero
                && (snapshotTarget - snapshot.PlayerPosition).LengthSquared() > 0.01f;

            if (data.Kind is EffectRangeData.AoEKind.EnemyCenteredCircle
                or EffectRangeData.AoEKind.EnemyCenteredDonut
                or EffectRangeData.AoEKind.Cross)
            {
                if (data.IsGTAction)
                {
                    // Ground targeted effects are centered on the ground position they were cast
                    // at - not on an entity that happens to stand there.
                    target = serverTargetPos
                        ?? (snapshot.TargetPosition != Vector3.Zero ? snapshot.TargetPosition : origin);
                }
                else if (isSelfTargeted)
                {
                    // Point blank AoE: the circle is centered on the caster.
                    target = origin;
                }
                else
                {
                    // Targeted AoE: the circle is centered on the target.
                    target = snapshotTargetUsable
                        ? snapshotTarget
                        : liveTarget ?? serverTargetPos ?? origin;
                }
            }
            else if (data.Kind is EffectRangeData.AoEKind.SelfCenteredCircle
                or EffectRangeData.AoEKind.SelfCenteredDonut)
            {
                target = origin;
            }
            else
            {
                // Directional shape (cone/line): the effect goes from the cast-time origin towards
                // the cast target. The character facing is only a fallback - the facing does not
                // necessarily match the direction of the effect.
                // The cast-time target position is the most accurate reference for the player's
                // own actions. Pet actions always use the live position of the target, because
                // their snapshot belongs to the player that summoned the pet.
                target = isSelfTargeted
                    ? origin
                    : (snapshotTargetUsable ? snapshotTarget : liveTarget ?? origin);
            }

            EffectRangeDrawing.AddEffectRange(data, origin, target, rotation,
                targetRotation: liveTargetRotation);

            var angle = data is DirectionalCone cone ? cone.CentralAngleCycles : 0f;
            Plugin.LogDebug($"[ActionEffectHook] DRAW: Action={actionId}, SourceSeq={sourceSeq}, HeaderTarget={headerTargetId:X}, SelfTargeted={isSelfTargeted}, Kind={data.Kind}, Origin={origin}, Target={target}, Rot={rotation:F3}, Range={data.EffectRange}, Angle={angle:F3}cycles ({angle*360:F1}°), IsPet={isPetSource}");
        }
        catch (Exception e)
        {
            Plugin.PluginLog.Error(e, "[ActionEffectHook] Detour error");
        }

        _hook?.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
    }

    private static IGameObject? ResolveTargetEntity(uint targetEntityId)
    {
        if (targetEntityId == 0 || targetEntityId == Game.InvalidGameObjectId) return null;
        return Plugin.ObjectTable.SearchByEntityId(targetEntityId);
    }

    private static bool ShouldDraw(EffectRangeData data, bool isPetSource, IGameObject? petEntity)
    {
        if (!Game.IsPlayerLoaded) return false;
        if (ActionData.IsActionBlacklisted(data.ActionId)) return false;

        // Harmful / beneficial filter - actions without a known harmfulness are not drawn.
        if (!EffectRangeDataManager.ShouldDrawForHarmfulness(data)) return false;

        if (data.IsGTAction && !Plugin.Config.DrawGT) return false;

        // Pet-specific config checks (mirrors the original plugin)
        if (isPetSource && petEntity != null)
        {
            if (PetWatcher.IsNamelessPet(petEntity))
            {
                // Ground placed object (e.g. the old ACN turrets) - only drawn with the GT option.
                if (!Plugin.Config.DrawGT) return false;
            }
            else if (ClassJobWatcher.IsCurrentClassJobACNRelated())
            {
                // Carbuncle, egi, fairy, ... of ACN / SMN / SCH
                if (!Plugin.Config.DrawACNPets) return false;
            }
            else
            {
                // Pet of any other job
                if (!Plugin.Config.DrawSummonedCompanions) return false;
            }
        }

        // Special and artillery actions are gated by DrawEx on this path as well. Having an
        // EffectRange must not bypass the category option merely because no snapshot exists.
        var category = data.Category;
        if (!ActionData.IsCombatActionCategory(category)
            && !(Plugin.Config.DrawEx && ActionData.IsSpecialOrArtilleryActionCategory(category)))
            return false;

        return true;
    }

    private static bool CheckShouldDrawPostCustomisation(EffectRangeData data)
    {
        if (data.EffectRange == 0 && !data.IsGTAction) return false;

        if (!EffectRangeDataManager.ShouldDrawForHarmfulness(data)) return false;
        if (data.IsGTAction && !Plugin.Config.DrawGT) return false;

        return true;
    }
}