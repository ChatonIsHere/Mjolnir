using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// Anyone can take hold of a bound hammer, but only its owner can move it: while only other players hold it, the server
// keeps it kinematic. The game syncs that to every client, so their hands can't shift it either. Attuned legendaries
// that aren't bound (Hofund, Ullr's Bow) are as heavy for anyone else (TickWhole).
internal static class Weight
{
    private const float WholeSeconds = 0.25f;
    private static readonly HashSet<Pickup> Pinned = new();
    private static readonly List<Pickup> Freed = new();
    private static float _nextWhole;

    public static void TickWhole()
    {
        if (Time.time < _nextWhole) return;
        _nextWhole = Time.time + WholeSeconds;
        foreach (var p in Store.AllPrints)
        {
            var item = p.Pickup;
            if (item == null || !p.IsWhole || p.Tier != Tier.Legendary || !p.Attuned || item.Rigidbody == null) continue;
            bool pin = item.IsInteractedWith && !HeldByAny(item, p.Owner) && !Odin.IsOn(Holder(item));
            if (!pin) continue;
            if (Pinned.Add(item) && Config.Debug) Core.Log.Msg($"{p.OwnerName}'s {p.What} is too heavy for {Holder(item)?.UserInfo?.Username}.");
            if (!item.Rigidbody.isKinematic) item.Rigidbody.isKinematic = true;
        }
        // Let go of (or back in its owner's hand): free to move again.
        foreach (var item in Pinned)
            if (item == null || !item.IsInteractedWith || (Store.Of(item) is { } p && HeldByAny(item, p.Owner))) Freed.Add(item);
        foreach (var item in Freed)
        {
            Pinned.Remove(item);
            if (item != null && item.Rigidbody != null && !item.IsDocked) item.Rigidbody.isKinematic = false;
        }
        Freed.Clear();
    }

    // check: the once-a-second look (the dock guard needs no more).
    public static void Tick(Bound b, bool check)
    {
        var pickup = b.Pickup;
        bool pin = pickup.IsInteractedWith && !HeldBy(b, b.Owner) && Odin.AdminHolding(b) == null && b.Mode != Mode.Returning;
        if (pin && !b.Pinned)
        {
            b.Pinned = true;
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer is too heavy for {Holder(b)}.");
        }
        else if (!pin && b.Pinned) Release(b);
        if (b.Pinned && b.Body != null && !b.Body.isKinematic) b.Body.isKinematic = true;
        if (check) GuardDock(b);
    }

    public static void Release(Bound b)
    {
        if (!b.Pinned) return;
        b.Pinned = false;
        if (b.Body != null && !b.Pickup.IsDocked) b.Body.isKinematic = false;
    }

    // Another player's belt or bag is no place for it: it falls back out.
    private static void GuardDock(Bound b)
    {
        var dock = b.Pickup.Dock;
        if (dock == null) return;
        var body = dock.GetComponentInParent<PlayerController>();
        if (body?.NetworkPlayer?.UserInfo == null || Odin.Wields(b, body.NetworkPlayer)) return;
        if (Config.Debug) Core.Log.Msg($"{body.NetworkPlayer.UserInfo.Username} docked {b.OwnerName}'s hammer; undocking it.");
        b.Pickup.Undock(null, isScalingBack: true, 1);
    }

    public static bool HeldBy(Bound b, int player) => HeldByAny(b.Pickup, player);

    public static bool HeldByAny(Pickup pickup, int player)
    {
        foreach (var interactor in pickup.Interactors)
        {
            var who = interactor?.Controller?.PlayerController?.NetworkPlayer;
            if (who?.UserInfo != null && who.UserInfo.Identifier == player) return true;
        }
        return false;
    }

    // The first player holding it, for logs and pulls.
    public static Player Holder(Bound b) => Holder(b.Pickup);

    public static Player Holder(Pickup pickup)
    {
        foreach (var interactor in pickup.Interactors)
        {
            var who = interactor?.Controller?.PlayerController?.NetworkPlayer;
            if (who != null) return who;
        }
        return null;
    }
}
