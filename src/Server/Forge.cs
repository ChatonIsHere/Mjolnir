using System;
using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// Anvils, and forging a part onto a weapon's side where it wouldn't go by hand (Stormbreaker's hammer head, on a Craft
// Piece Side on its handle's axe slot).
internal static class Forge
{
    // The Craft Piece Sides with a top slot (2 and 4 way; the 1 way only hangs a part underneath).
    public static readonly uint[] Pieces = { 24046, 32160 };
    private const int TopSlot = 1;
    // How far from an anvil an item may lie.
    private const float AnvilMeters = 1.2f;
    public const uint AnvilPrefab = 23182;
    private static readonly Collider[] Found = new Collider[256];

    public static bool OnAnvil(Vector3 at, float within = AnvilMeters)
    {
        int n = Physics.OverlapSphereNonAlloc(at, within, Found, ~0, QueryTriggerInteraction.Collide);
        bool anvil = false;
        for (int i = 0; i < n; i++)
        {
            var entity = Found[i]?.GetComponentInParent<Alta.Networking.NetworkEntity>();
            var root = entity?.PrefabRoot ?? entity;
            if (root != null && root.name.IndexOf("Anvil", StringComparison.OrdinalIgnoreCase) >= 0) anvil = true;
            Found[i] = null;
        }
        return anvil;
    }

    public static bool IsPiece(CraftingPart part) =>
        part?.Entity?.Prefab != null && Array.IndexOf(Pieces, part.Entity.Prefab.Hash) >= 0 && part.ConnectedTo == null && !HasParts(part);

    // The piece onto the handle's free axe slot and the part onto the piece's top slot, so it stands out to the side.
    public static bool FuseSide(CraftingPart handle, CraftingPart part, CraftingPart piece)
    {
        if (handle == null || part?.Insert == null || piece == null) return false;
        JointSlot slot = null;
        foreach (var s in handle.Slots)
            if (!s.IsUsed && AxeSlot(s)) slot = s;
        if (slot == null || !slot.TryConnect(piece, true)) return false;
        return piece.Slots.Length > TopSlot && !piece.Slots[TopSlot].IsUsed && piece.Slots[TopSlot].TryConnect(part, true);
    }

    private static bool AxeSlot(JointSlot slot)
    {
        foreach (var t in slot.Types)
            if (t != null && t.name == "Slot AxeType") return true;
        return false;
    }

    public static bool HasParts(CraftingPart part)
    {
        foreach (var s in part.Slots)
            if (s.ConnectedPart != null) return true;
        return false;
    }
}
