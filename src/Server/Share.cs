using UnityEngine;

namespace Runeforged;

// Charge sharing: two bound hammers touched head to head, one charged more than the other, arc across and even out,
// so a friend can top you up mid-fight.
internal static class Share
{
    private const float CheckSeconds = 0.2f;
    // Heads this close (m), and charges this far apart (0-1), to arc.
    private const float TouchMeters = 0.35f, LeastGap = 0.1f;
    private static float _next;
    private static readonly System.Collections.Generic.List<Bound> Seen = new();

    public static void Tick()
    {
        float now = Time.time;
        if (now < _next) return;
        _next = now + CheckSeconds;
        var all = Seen;
        all.Clear();
        all.AddRange(Hammers.All);
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i];
            if (!Ready(a, out var at)) continue;
            for (int j = i + 1; j < all.Count; j++)
            {
                var b = all[j];
                if (Mathf.Abs(a.Overcharge - b.Overcharge) < LeastGap || !Ready(b, out var bt) || (at - bt).sqrMagnitude > TouchMeters * TouchMeters) continue;
                Even(a, b, now);
            }
        }
        all.Clear();
    }

    private static bool Ready(Bound b, out Vector3 head)
    {
        head = default;
        if (b.Entity == null || b.Pickup == null || b.Pickup.IsDocked || b.Flying || b.Firing) return false;
        if (!Recipes.Parts(b.Pickup, b.Recipe, out var part, out _) || part == null) return false;
        head = part.transform.position;
        return true;
    }

    private static void Set(Bound b, float level, float now)
    {
        b.Overcharge = level;
        b.OverchargedUntil = now + Config.OverchargeSeconds;
        Stormcall.SendCharge(b);
    }

    private static void Even(Bound a, Bound b, float now)
    {
        float was = a.Overcharge, wasB = b.Overcharge;
        float even = (was + wasB) * 0.5f;
        Set(a, even, now);
        Set(b, even, now);
        Wire.SendToAll(WireKind.Share, a.Entity.Identifier, true, text: b.Entity.Identifier.ToString(System.Globalization.CultureInfo.InvariantCulture));
        RuneMarks.Flare(a.Pickup, Futhark.Gebo);
        RuneMarks.Flare(b.Pickup, Futhark.Gebo);
        Core.Log.Msg($"{a.OwnerName}'s and {b.OwnerName}'s hammers shared their charge ({was:P0} and {wasB:P0}, now {even:P0} each).");
    }
}
