using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using ActionEffectRangeReborn.Actions;
using ActionEffectRangeReborn.Actions.Data;
using System.Collections.Generic;
using System.Numerics;

namespace ActionEffectRangeReborn.Helpers;

internal unsafe static class ActionManagerHelper
{
    internal static IntPtr AddressUseAction => (IntPtr)ActionManager.MemberFunctionPointers.UseAction;
    internal static IntPtr AddressUseActionLocation => (IntPtr)ActionManager.MemberFunctionPointers.UseActionLocation;

    private static ActionManager* GetActionManager() => ActionManager.Instance();

    public static ushort CurrentSeq
    {
        get
        {
            var am = GetActionManager();
            return am != null ? am->LastUsedActionSequence : (ushort)0;
        }
    }

    public static uint CastingActionId
    {
        get
        {
            var am = GetActionManager();
            return am != null ? am->CastActionId : 0u;
        }
    }

    public static float CastRotation
    {
        get
        {
            var am = GetActionManager();
            return am != null ? am->CastRotation : 0f;
        }
    }

    public static Vector3 CastTargetPosition
    {
        get
        {
            var am = GetActionManager();
            return am != null ? am->CastTargetPosition : Vector3.Zero;
        }
    }

    public static ulong CastTargetObjectId
    {
        get
        {
            var am = GetActionManager();
            // Keep the composite GameObjectId (object id plus type), not just its uint part.
            return am != null ? am->CastTargetId.Id : 0ul;
        }
    }

    public static bool IsCasting
    {
        get
        {
            var am = GetActionManager();
            return am != null && am->CastActionId != 0;
        }
    }

    // ===== Cast Snapshots (Sequence-based, like original) =====
    private static readonly Dictionary<ushort, SeqSnapshot> _snapshotsBySeq = new();
    private static readonly object _snapshotsLock = new();

    public static void RecordCastSnapshot(SeqSnapshot snapshot)
    {
        lock (_snapshotsLock)
        {
            _snapshotsBySeq[snapshot.Sequence] = snapshot;
            CleanOldSnapshots();
        }
    }

    public static bool TryGetCastSnapshot(ushort sequence, out SeqSnapshot snapshot)
    {
        lock (_snapshotsLock)
        {
            CleanOldSnapshots();
            // Do not consume: one cast can produce a primary and several additional effects.
            return _snapshotsBySeq.TryGetValue(sequence, out snapshot);
        }
    }

    // For additional effects: find snapshot by actionId when SourceSequence is 0
    public static bool TryFindSnapshotForAdditionalEffect(uint actionId, out SeqSnapshot snapshot)
    {
        lock (_snapshotsLock)
        {
            CleanOldSnapshots();
            // Find most recent snapshot whose ActionId matches or is related to this actionId
            SeqSnapshot? found = null;
            foreach (var kvp in _snapshotsBySeq)
            {
                var snap = kvp.Value;
                // Check if the snapshot's action is related to this effect
                if (snap.ActionId == actionId || ActionData.AreRelatedPlayerTriggeredActions(snap.ActionId, actionId))
                {
                    if (found == null || snap.Time > found.Value.Time)
                        found = snap;
                }
            }

            if (found.HasValue)
            {
                // Keep the snapshot until it expires: the primary effect and other additional
                // effects from the same cast still need the same cast-time state.
                snapshot = found.Value;
                return true;
            }

            snapshot = default;
            return false;
        }
    }

    private static void CleanOldSnapshots()
    {
        var keysToRemove = new List<ushort>();
        foreach (var kvp in _snapshotsBySeq)
        {
            if (kvp.Value.IsExpired)
                keysToRemove.Add(kvp.Key);
        }
        foreach (var key in keysToRemove)
            _snapshotsBySeq.Remove(key);
    }

    public static void ClearSnapshots()
    {
        lock (_snapshotsLock)
        {
            _snapshotsBySeq.Clear();
        }
    }
}