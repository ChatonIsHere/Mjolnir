using Alta.Blacksmithing;
using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// Lightning-forging a spear: strike a spear head and a Rod Long lying together on an anvil with your charged hammer,
// and the head fuses onto the rod's end. Spear heads also snap on by hand now (Spears.cs); this is the smith's way.
// The spear is mundane: enchanting and the legendary rite make it more (Gungnir).
internal static class SpearForge
{
    // How far apart the head and the rod may lie.
    private const float Beside = 1f;
    private static readonly Collider[] Found = new Collider[64];

    // From Lightforge's strike: the struck item is a spear head or a bare Rod Long, with the other beside it.
    public static bool Forge(Bound b, Pickup target)
    {
        var part = target.CraftingPart;
        if (part == null || part.ConnectedTo != null) return false;
        CraftingPart head, rod;
        if (IsHead(part)) { head = part; rod = Near(target.transform.position, IsRod); }
        else if (IsRod(part)) { rod = part; head = Near(target.transform.position, IsHead); }
        else return false;
        if (head == null || rod == null || !Fuse(rod, head)) return false;
        Wire.SendToAll(WireKind.Bound, rod.Entity.Identifier, true);
        Core.Log.Msg($"{b.OwnerName}'s lightning forged a spear: {head.Entity.Prefab.name} on a Rod Long.");
        return true;
    }

    // The head onto the rod's end (finished first: an unfinished forged part won't join anything).
    public static bool Fuse(CraftingPart rod, CraftingPart head)
    {
        if (rod == null || head?.Insert == null || head.ConnectedTo != null) return false;
        foreach (var forged in head.GetComponentsInChildren<ForgedModel>())
            if (!forged.IsDone) forged.ForceComplete(isPlayingEffects: false);
        foreach (var slot in rod.Slots)
            if (!slot.IsUsed && EndSlot(slot)) return slot.TryConnect(head, true);
        return false;
    }

    private static bool IsHead(CraftingPart p) =>
        p?.Entity?.Prefab != null && Recipes.IsSpearHead(p.Entity.Prefab.Hash) && p.ConnectedTo == null && !HasParts(p);

    private static bool IsRod(CraftingPart p) =>
        p?.Entity?.Prefab != null && p.Entity.Prefab.Hash == Recipes.SpearShaft && p.ConnectedTo == null && !HasParts(p);

    private static CraftingPart Near(Vector3 at, System.Func<CraftingPart, bool> want)
    {
        int n = Physics.OverlapSphereNonAlloc(at, Beside, Found, ~0, QueryTriggerInteraction.Ignore);
        CraftingPart found = null;
        for (int i = 0; i < n; i++)
        {
            var pickup = Found[i]?.attachedRigidbody?.GetComponentInParent<Pickup>();
            Found[i] = null;
            if (found != null || pickup == null || pickup.IsInteractedWith || pickup.IsDocked) continue;
            if (want(pickup.CraftingPart)) found = pickup.CraftingPart;
        }
        return found;
    }

    // The rod's end slot: the one that takes a sword or a hammer head.
    private static bool EndSlot(JointSlot slot)
    {
        foreach (var t in slot.Types)
            if (t != null && t.name == "Slot SwordType") return true;
        return false;
    }

    private static bool HasParts(CraftingPart part)
    {
        foreach (var s in part.Slots)
            if (s.ConnectedPart != null) return true;
        return false;
    }
}
