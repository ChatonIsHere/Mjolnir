using System;
using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// Forging Stormbreaker: under open sky, a charged mythril Metal Hammer Head on a Rod Long strikes a mythril Axe Head
// GreatCurve lying on an anvil with a Craft Piece Side 2Way or 4Way beside it, and lightning fuses them on: the piece onto the
// handle's side slot beside the head, the blade onto the piece, so it stands out to the side (neither goes there by
// hand). After that it's an ordinary item.
internal static class Forge
{
    private const uint MetalHead = 22876, RodLong = 44066, GreatCurve = 10056;
    // The Craft Piece Sides with a top slot (2 and 4 way; the 1 way only hangs the blade underneath).
    private static readonly uint[] Pieces = { 24046, 32160 };
    private const int TopSlot = 1;
    // How far from the blade its piece may lie on the anvil.
    private const float PieceMeters = 0.5f;
    // How close the head must come to the blade, how fast it must be moving (a strike, not a touch), and how far the
    // blade may lie from an anvil.
    private const float StrikeMeters = 0.35f, StrikeSpeed = 1.5f, AnvilMeters = 1.2f;
    private static readonly Collider[] Found = new Collider[256];

    public static bool Candidate(Bound b) =>
        b.Axe == null && !b.Trial && b.Recipe.Head.Prefab == MetalHead && b.Recipe.Handle.Prefab == RodLong
        && string.Equals(b.Metal, "Mythril", StringComparison.OrdinalIgnoreCase);

    // Each physics step for a bound hammer: a candidate, charged and in its owner's hand, striking a blade on an anvil.
    public static void Tick(Bound b, float dt)
    {
        if (!Candidate(b) || !b.Overcharged || !Weight.HeldBy(b, b.Owner))
        {
            b.ForgeHead = Vector3.zero;
            return;
        }
        if (!Recipes.Parts(b.Pickup, b.Recipe, out var head, out _)) return;
        var at = head.transform.position;
        float speed = b.ForgeHead == Vector3.zero ? 0f : (at - b.ForgeHead).magnitude / Mathf.Max(dt, 0.001f);
        b.ForgeHead = at;
        if (speed < StrikeSpeed) return;
        var blade = BladeNear(at, StrikeMeters, needAnvil: true);
        // The fusing is lightning: it needs open sky over the anvil.
        if (blade != null && Sky.Open(blade.transform.position) && PieceNear(blade.transform.position, PieceMeters) is { } piece)
            Fuse(b, blade, piece);
    }

    // A loose mythril Axe Head GreatCurve within reach of the point (lying near an anvil, if asked).
    public static CraftingPart BladeNear(Vector3 at, float reach, bool needAnvil)
    {
        int n = Physics.OverlapSphereNonAlloc(at, reach, Found, ~0, QueryTriggerInteraction.Ignore);
        CraftingPart blade = null;
        for (int i = 0; i < n && blade == null; i++)
        {
            var pickup = Found[i]?.attachedRigidbody?.GetComponentInParent<Pickup>();
            var part = pickup?.CraftingPart;
            if (part?.Entity?.Prefab == null || part.Entity.Prefab.Hash != GreatCurve || part.ConnectedTo != null) continue;
            if (pickup.IsInteractedWith || pickup.IsDocked || HasParts(part)) continue;
            if (!string.Equals(part.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial?.name, "Mythril", StringComparison.OrdinalIgnoreCase)) continue;
            blade = part;
        }
        for (int i = 0; i < n; i++) Found[i] = null;
        if (blade == null || !needAnvil) return blade;
        return OnAnvil(blade.transform.position) ? blade : null;
    }

    public static bool OnAnvil(Vector3 at)
    {
        int n = Physics.OverlapSphereNonAlloc(at, AnvilMeters, Found, ~0, QueryTriggerInteraction.Collide);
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

    // A loose Craft Piece Side with nothing on it, within reach of the point.
    public static CraftingPart PieceNear(Vector3 at, float reach)
    {
        int n = Physics.OverlapSphereNonAlloc(at, reach, Found, ~0, QueryTriggerInteraction.Ignore);
        CraftingPart piece = null;
        for (int i = 0; i < n && piece == null; i++)
        {
            var pickup = Found[i]?.attachedRigidbody?.GetComponentInParent<Pickup>();
            var part = pickup?.CraftingPart;
            if (part?.Entity?.Prefab == null || Array.IndexOf(Pieces, part.Entity.Prefab.Hash) < 0 || part.ConnectedTo != null) continue;
            if (pickup.IsInteractedWith || pickup.IsDocked || HasParts(part)) continue;
            piece = part;
        }
        for (int i = 0; i < n; i++) Found[i] = null;
        return piece;
    }

    // The piece onto the handle's side axe slot and the blade onto the piece, with lightning.
    public static bool Fuse(Bound b, CraftingPart blade, CraftingPart piece)
    {
        if (!Recipes.Parts(b.Pickup, b.Recipe, out _, out var handle) || blade.Insert == null || piece == null) return false;
        JointSlot slot = null;
        foreach (var s in handle.Slots)
            if (!s.IsUsed && AxeSlot(s)) slot = s;
        if (slot == null || !slot.TryConnect(piece, true)) return false;
        // On the piece's top slot, so the blade stands level with the head.
        bool on = piece.Slots.Length > TopSlot && !piece.Slots[TopSlot].IsUsed && piece.Slots[TopSlot].TryConnect(blade, true);
        if (!on)
        {
            Core.Log.Warning($"Forging {b.OwnerName}'s hammer: the blade wouldn't go on the craft piece.");
            return false;
        }
        Stormcall.EndOvercharge(b);
        Metals.Apply(b);
        Tassel.Send(b);
        Store.Track(b);
        Store.Changed();
        Wire.SendToAll(WireKind.Bound, b.Entity.Identifier, true);
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        Core.Log.Msg($"{b.OwnerName} forged Stormbreaker{(b.Stormbreaker ? "" : " (but it isn't: check the metals)")}.");
        return true;
    }

    private static bool AxeSlot(JointSlot slot)
    {
        foreach (var t in slot.Types)
            if (t != null && t.name == "Slot AxeType") return true;
        return false;
    }

    private static bool HasParts(CraftingPart part)
    {
        foreach (var s in part.Slots)
            if (s.ConnectedPart != null) return true;
        return false;
    }
}
