namespace Runeforged;

// Anyone can take hold of a bound hammer, but only its owner can move it: while only other players hold it, the server
// keeps it kinematic. The game syncs that to every client, so their hands can't shift it either.
internal static class Weight
{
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
