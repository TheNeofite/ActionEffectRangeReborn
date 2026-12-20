using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using System;

namespace ActionEffectRangeReborn.Helpers;

/// <summary>
/// Detects the player's pets and pet-like objects (carbuncles, egis, ACN companions, ...).
/// </summary>
/// <remarks>
/// The pets are detected by their object id and their ownership - not by a hard coded list of
/// base ids. The base ids change with every game patch (e.g. the 7.x egis "Ifrit II",
/// "Garuda II" and "Titan II" use new models) and a player can have several pets summoned at
/// the same time, so a list would only ever match one of them.
/// </remarks>
internal static class PetWatcher
{
    /// <summary>
    /// Finds the pet-like object with the given object id that belongs to the local player.
    /// </summary>
    /// <returns><c>true</c> if the object was found and belongs to the player.</returns>
    public static bool TryGetOwnedPet(uint objectId, out IGameObject? pet)
    {
        pet = null;
        if (objectId == 0) return false;

        var player = Plugin.ObjectTable.LocalPlayer;
        if (player == null) return false;

        foreach (var obj in Plugin.ObjectTable)
        {
            // Receive supplies an EntityId, not the composite GameObjectId used by SearchById.
            if (obj.EntityId != objectId) continue;

            // An object kind alone does not prove ownership - companions of other players are
            // present in the same global object table.
            if (obj.OwnerId != player.EntityId) return false;

            // Battle NPC owned by the player: carbuncle, egi, ACN companion, summoned boss, ...
            // Companion covers chocobos and similar companion objects.
            if (obj is IBattleNpc || obj.ObjectKind == ObjectKind.Companion)
            {
                pet = obj;
                return true;
            }

            return false;
        }

        return false;
    }

    /// <summary>
    /// Ground placed pet-like objects (e.g. the old ACN turrets) have no name - the regular
    /// pets (carbuncle, egi, fairy, ...) do.
    /// </summary>
    public static bool IsNamelessPet(IGameObject pet)
        => string.IsNullOrEmpty(pet.Name.TextValue);

    /// <summary>
    /// The base id of the pet - 0 if the object has none (e.g. the companion).
    /// </summary>
    public static uint GetPetBaseId(IGameObject pet)
        => pet is IBattleNpc npc ? npc.BaseId : 0u;
}
