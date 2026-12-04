using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Alta.Intelligence;
using Alta.Networking;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Stormbreaker's Bifrost: two circles, round its owner and round itself, swap their players, creatures and loose
// items under a rainbow column. Players are carried up and lowered; the hammer then flies to its owner's hand.
internal static class Bifrost
{
    private const float Height = 4f;
    private static readonly Collider[] Found = new Collider[256];
    private static readonly RaycastHit[] Hits = new RaycastHit[16];

    private sealed class Moving
    {
        public NetworkEntity Entity;
        public Transform Root;
        public Rigidbody Body;
        public PlayerController Player;
        public Vector3 Offset;
        public Vector3 To;
        public bool Grounded;
    }

    // A call with the trigger held (Recall.Trigger) while Stormbreaker hovers: it opens with charge left, open sky over
    // both, and nothing solid between its owner's eyes and it. sight false skips that last one, for the console.
    public static bool Try(Bound b, Player player, bool sight = true)
    {
        if (!b.Stormbreaker || b.Pickup.IsInteractedWith || !Recall.Playing(player)) return false;
        if (!b.Overcharged)
        {
            Core.Log.Msg($"{b.OwnerName}'s Bifrost: Stormbreaker has no Thor charge.");
            return false;
        }
        var pc = player.PlayerController;
        if (pc == null) return false;
        // Only from a hover (a flick up first), so a call with the trigger held by chance stays a call.
        if (b.Mode != Mode.Hover)
        {
            Core.Log.Msg($"{b.OwnerName}'s Bifrost: Stormbreaker isn't hovering.");
            return false;
        }
        float range = Range(b);
        if ((b.Body.position - pc.PlayerFeetPosition).sqrMagnitude > range * range)
        {
            Core.Log.Msg($"{b.OwnerName}'s Bifrost: Stormbreaker is more than {range:F0} m away.");
            return false;
        }
        if (!Ground(b.Body.position, b.Pickup.transform, out _))
        {
            Core.Log.Msg($"{b.OwnerName}'s Bifrost: no ground under Stormbreaker.");
            return false;
        }
        if (!Sky.Open(pc.Head.position) || !Sky.Open(b.Body.position))
        {
            Core.Log.Msg($"{b.OwnerName}'s Bifrost: no open sky over {(Sky.Open(pc.Head.position) ? "Stormbreaker" : "them")}.");
            return false;
        }
        if (sight && !Flight.Sees(pc.Head.position, b.Body.worldCenterOfMass, Avoidance.SolidFor(b)))
        {
            Core.Log.Msg($"{b.OwnerName}'s Bifrost: Stormbreaker is out of sight.");
            return false;
        }
        Open(b, player, pc);
        return true;
    }

    private const int RiseMs = 1500, LowerMs = 1500;
    // How long a column stands: the ride up and down, and a moment more.
    private const float RideSeconds = (RiseMs + LowerMs) / 1000f + 1.5f;

    // Rank II: bigger circles, from twice as far.
    private const float RankIIScale = 1.5f;
    public static float Range(Bound b) => Config.BifrostRange * (b.Rank >= 2 ? 2f : 1f);

    private static async void Open(Bound b, Player player, PlayerController pc)
    {
        try
        {
            float radius = Config.BifrostRadius * (b.Rank >= 2 ? RankIIScale : 1f), lift = Config.BifrostLift;
            var here = Ground(pc.PlayerFeetPosition, null, out var a) ? a : pc.PlayerFeetPosition;
            var there = Ground(b.Body.position, b.Pickup.transform, out var t) ? t : b.Body.position;
            Stormcall.EndOvercharge(b);
            Flight.Stop(b);
            Column(here, radius, RideSeconds);
            Column(there, radius, RideSeconds);
            RuneMarks.Flare(b.Pickup, Futhark.Dagaz);
            Core.Log.Msg($"{b.OwnerName} opens the Bifrost between {here:F1} and {there:F1} ({Vector3.Distance(here, there):F0} m).");
            // The players are read now, while they're on the ground, and carried up the column.
            var fromHere = Gather(here, radius, b, players: true);
            var fromThere = Gather(there, radius, b, players: true);
            if (lift > 0f)
                foreach (var m in fromHere.Concat(fromThere))
                    if (m.Player?.NetworkPlayer is { } p) Carry(p, up: true, lift);
            await Task.Delay(lift > 0f ? RiseMs + 100 : 500);
            // Then the creatures and loose items, and everything swaps.
            fromHere.AddRange(Gather(here, radius, b, players: false));
            fromThere.AddRange(Gather(there, radius, b, players: false));
            int moved = Move(fromHere, there) + Move(fromThere, here);
            if (Config.Debug) Core.Log.Msg($"The Bifrost swapped {fromHere.Count} and {fromThere.Count} ({moved} moved).");
            await Lower(fromHere.Concat(fromThere).Where(m => m.Player != null).ToList(), lift);
            if (Hammers.Of(b.Owner, b.Hand) == b && pc != null && Recall.Playing(player))
            {
                var hand = pc.RightController.Interactor.IsInteracting ? pc.LeftController : pc.RightController;
                if (!hand.Interactor.IsInteracting) Flight.Recall(b, player, hand);
            }
        }
        catch (Exception e)
        {
            Core.Log.Error($"Bifrost: {e}");
        }
    }

    // Each player lowered from the sky once their game has put them at the other end.
    private static async Task Lower(List<Moving> arriving, float lift)
    {
        for (int waited = 0; arriving.Count > 0 && waited < 80; waited++)
        {
            await Task.Delay(100);
            for (int i = arriving.Count - 1; i >= 0; i--)
            {
                var m = arriving[i];
                if (m.Player == null)
                {
                    arriving.RemoveAt(i);
                    continue;
                }
                var feet = m.Player.PlayerFeetPosition;
                if (new Vector2(feet.x - m.To.x, feet.z - m.To.z).sqrMagnitude > 9f) continue;
                arriving.RemoveAt(i);
                if (lift > 0f && m.Player.NetworkPlayer is { } p) Carry(p, up: false, lift);
            }
        }
    }

    // Hofund's mini Bifrost (Hofund.cs): the players standing in the circle round `from` go up its column and come down
    // round `to`, as they stood, within `spread` of it. Those it takes.
    public static List<PlayerController> Take(Vector3 from, float radius, Vector3 to, float spread)
    {
        var going = Gather(from, radius, null, players: true);
        foreach (var m in going) m.Offset *= spread / radius;
        Column(from, radius, RideSeconds);
        Ride(going, to, spread);
        return going.Select(m => m.Player).ToList();
    }

    // And back: these players, wherever they are now, set down round `to`, within `spread` of it.
    public static void Bring(List<PlayerController> players, Vector3 to, float spread)
    {
        var going = new List<Moving>();
        foreach (var pc in players)
        {
            if (pc == null || pc.NetworkPlayer is not { } p || !Recall.Playing(p)) continue;
            var o = UnityEngine.Random.insideUnitCircle * spread;
            going.Add(new Moving { Player = pc, Offset = new Vector3(o.x, 0f, o.y), Grounded = true });
            if (going.Count == 1) Column(pc.PlayerFeetPosition, spread, RideSeconds);
        }
        Ride(going, to, spread);
    }

    private static async void Ride(List<Moving> going, Vector3 to, float radius)
    {
        try
        {
            if (going.Count == 0) return;
            float lift = Config.BifrostLift;
            Column(to, radius, RideSeconds);
            if (lift > 0f)
                foreach (var m in going)
                    if (m.Player?.NetworkPlayer is { } p) Carry(p, up: true, lift);
            await Task.Delay(lift > 0f ? RiseMs + 100 : 500);
            Move(going, to);
            await Lower(going.ToList(), lift);
        }
        catch (Exception e)
        {
            Core.Log.Error($"Bifrost: {e}");
        }
    }

    // The Bifrost's swirling column over the circle, and its mark burnt into the ground for half a minute.
    private static void Column(Vector3 at, float radius, float seconds)
    {
        Fx.Play("bifrost", at, new FxOptions { Duration = seconds, Scale = radius / 2f });
        Fx.Play("bifrost-scorch", at, new FxOptions { Duration = 30f, Silent = true, Delay = 0.15f, Scale = radius / 2f });
    }

    private static void Carry(Player p, bool up, float height) =>
        Wire.Send(p, WireKind.Lift, 0, up, height.ToString(System.Globalization.CultureInfo.InvariantCulture), millis: (uint)(up ? RiseMs : LowerMs));

    // Players up and about, creatures, and loose items (not held, docked, fixed or part of something), in the circle.
    private static List<Moving> Gather(Vector3 centre, float radius, Bound b, bool players)
    {
        var list = new List<Moving>();
        var seen = new HashSet<Transform>();
        foreach (var p in Player.AllPlayers)
        {
            if (!players) break;
            if (p is not Player player || !Recall.Playing(player) || player.PlayerController is not { } pc) continue;
            var feet = pc.PlayerFeetPosition;
            if (!Inside(feet, centre, radius)) continue;
            list.Add(new Moving { Player = pc, Offset = feet - centre, Grounded = true });
            seen.Add(pc.transform);
        }
        if (players) return list;
        foreach (var root in Targets.Near(centre, radius, Height))
        {
            var agent = root.GetComponentInChildren<Agent>();
            var t = agent?.Rigidbody != null ? agent.Rigidbody.transform : root.transform;
            if (!seen.Add(t)) continue;
            list.Add(new Moving { Entity = root, Root = t, Offset = t.position - centre, Grounded = true });
        }
        int n = Physics.OverlapSphereNonAlloc(centre, radius + 1f, Found, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var body = Found[i]?.attachedRigidbody;
            Found[i] = null;
            if (body == null || body.isKinematic) continue;
            var pickup = body.GetComponentInParent<Pickup>();
            var top = pickup?.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
            if (top == null || top == b.Pickup || top.Entity == null || top.IsInteractedWith || top.IsDocked || top.Rigidbody == null) continue;
            if (!Inside(top.transform.position, centre, radius) || !seen.Add(top.transform)) continue;
            list.Add(new Moving { Entity = top.Entity, Root = top.transform, Body = top.Rigidbody, Offset = top.transform.position - centre });
        }
        return list;
    }

    private static int Move(List<Moving> things, Vector3 centre)
    {
        int moved = 0;
        foreach (var m in things)
        {
            try
            {
                var to = centre + m.Offset;
                if (m.Grounded && Ground(to, m.Player != null ? m.Player.transform : m.Root, out var g)) to = g;
                m.To = to;
                if (m.Player != null)
                {
                    m.Player.ForceTeleportTo(to);
                }
                else if (m.Root != null)
                {
                    m.Root.position = to;
                    if (m.Body != null)
                    {
                        m.Body.position = to;
                        m.Body.velocity = Vector3.zero;
                    }
                    m.Entity?.ForcePositionSync();
                }
                else continue;
                moved++;
            }
            catch (Exception e)
            {
                Core.Log.Warning($"Bifrost couldn't move {m.Entity?.SafeName ?? "a player"}: {e.Message}");
            }
        }
        return moved;
    }

    private static bool Inside(Vector3 p, Vector3 centre, float radius)
    {
        var d = p - centre;
        if (Mathf.Abs(d.y) > Height) return false;
        d.y = 0f;
        return d.sqrMagnitude <= radius * radius;
    }

    // The ground under (or just above) a point, skipping anything that moves and the thing itself.
    private static bool Ground(Vector3 at, Transform self, out Vector3 ground)
    {
        ground = at;
        int n = Physics.RaycastNonAlloc(at + Vector3.up * 3f, Vector3.down, Hits, 10f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider == null || h.collider.attachedRigidbody != null || (self != null && h.collider.transform.IsChildOf(self))) continue;
            if (h.distance < best)
            {
                best = h.distance;
                ground = h.point;
            }
        }
        return best < float.MaxValue;
    }
}
