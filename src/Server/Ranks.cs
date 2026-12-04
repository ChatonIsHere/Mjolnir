using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Alta.Impact;
using Alta.Networking;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// The legendaries' rank II and III abilities that need their own state (design section 4, "Legendary weapons"). The
// rest live with what they improve: Mjolnir's stream fork (Discharge) and storm call (Storm), Gungnir's pierce
// (Flight.Struck), Stormbreaker's bigger Bifrost (Bifrost).
// - Gungnir III, Odin's mark: held pointing at a creature for MarkSeconds marks it (a marker only its owner sees), and
//   a throw anywhere near its way finds it.
// - Stormbreaker III, Thunder cleave: a charged throw leaves a lightning wall along its path that hits what crosses it.
// - Hofund II, Heimdall's sight: while held, creatures and players within SightMeters show through walls for its holder.
// - Hofund III, Rally: on the bridge, the trigger pulled pointing at a player sends everyone on it to them.
internal static class Ranks
{
    // Odin's mark: pointed at within MarkCone (degrees) out to MarkRange (m) for MarkSeconds marks it, for MarkLasts (s);
    // a throw within ThrowFinds (degrees) of the way to it, from no further than ThrowRange (m), locks straight on.
    private const float MarkCone = 3f, MarkRange = 80f, MarkSeconds = 0.6f, MarkLasts = 60f, MarkLook = 0.1f;
    private const float ThrowFinds = 60f, ThrowRange = 120f;
    private static readonly Color MarkColour = new(1f, 0.82f, 0.35f, 1f);

    public static void Mark(Bound b, Player holder, Vector3 tip, Vector3 butt)
    {
        float now = Time.time;
        if (now < b.NextMarkLook) return;
        b.NextMarkLook = now + MarkLook;
        var aimed = Targets.Ahead(tip, (tip - butt).normalized, MarkRange, MarkCone);
        if (aimed != b.MarkAim)
        {
            b.MarkAim = aimed;
            b.MarkAimSince = now;
            return;
        }
        if (aimed == null || aimed == b.Marked || now - b.MarkAimSince < MarkSeconds) return;
        MarkNow(b, holder, aimed);
    }

    // Marks it (also the console's rf mark).
    public static void MarkNow(Bound b, Player holder, NetworkEntity aimed)
    {
        Unmark(b);
        b.Marked = aimed;
        b.MarkedUntil = Time.time + MarkLasts;
        b.MarkFx = Fx.PlayFor(holder, "marker", aimed.transform.position,
            new FxOptions { FollowEntity = aimed.Identifier, Duration = MarkLasts, Color = MarkColour, Scale = 0.8f });
        RuneMarks.Flare(b.Pickup, Futhark.Ansuz);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName} marks {aimed.SafeName} with Gungnir.");
    }

    // The mark ends: its time is up, or the creature is dead or gone.
    public static void TickMark(Bound b)
    {
        if (b.Marked == null) return;
        var health = b.Marked.IsBeingDestroyed ? null : b.Marked.GetComponentInChildren<HealthObject>();
        if (Time.time > b.MarkedUntil || health == null || health.Health <= 0f) Unmark(b);
    }

    public static void Unmark(Bound b)
    {
        if (b.MarkFx != 0) Fx.Stop(b.MarkFx);
        b.MarkFx = 0;
        b.Marked = null;
    }

    // A Gungnir throw near the way to its mark: the mark, to lock onto.
    public static Target Marked(Bound b, Vector3 from, Vector3 velocity)
    {
        if (!b.Gungnir || b.Rank < 3 || b.Marked == null || velocity.sqrMagnitude < 0.01f) return null;
        var to = Targets.AimAt(b.Marked) - from;
        if (to.magnitude > ThrowRange || Vector3.Angle(velocity, to) > ThrowFinds) return null;
        return Targets.Of(b.Marked);
    }

    // Thunder cleave: from where a charged rank III Stormbreaker was thrown to where its way out ended (or CleaveMeters
    // on), a wall of lightning for CleaveSeconds. Each creature crossing it (within CleaveReach of the line) is hit once.
    // The wall stands from CleaveBelow under the path to CleaveAbove over it.
    private const float CleaveMeters = 25f, CleaveSeconds = 4f, CleaveReach = 1.2f, CleaveLook = 0.1f, CleaveDamage = 1.2f;
    private const float CleaveBelow = 3f, CleaveAbove = 1.5f;

    private sealed class Wall
    {
        public Vector3 From, To;
        public float Until, Damage;
        public ImpactTool Tool;
        public Bound By;
        public readonly HashSet<uint> Hit = new();
    }

    private static readonly List<Wall> Walls = new();
    private static float _nextWallLook;

    public static int Count => Walls.Count;

    public static void Thrown(Bound b)
    {
        b.Cleaving = b.Stormbreaker && b.Rank >= 3 && b.Overcharged;
        b.CleaveFrom = b.Body.position;
    }

    // Each step of a flight, and when it stops: the wall goes up once its way out is over.
    public static void Flying(Bound b)
    {
        if (!b.Cleaving || (b.Flying && b.Mode is Mode.Thrown or Mode.Homing && b.Distance < CleaveMeters)) return;
        b.Cleaving = false;
        var to = b.Body.position;
        if ((to - b.CleaveFrom).sqrMagnitude < 4f || b.Tool == null) return;
        Walls.Add(new Wall
        {
            From = b.CleaveFrom, To = to, Until = Time.time + CleaveSeconds, Tool = b.Tool, By = b,
            Damage = b.Tool.Damage * Blast.HeadDamage(b) * CleaveDamage * Storm.Boost,
        });
        DrawWall(b.CleaveFrom, to);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s Stormbreaker leaves a lightning wall {Vector3.Distance(b.CleaveFrom, to):F0} m long, {b.CleaveFrom:F1} to {to:F1}.");
    }

    // The wall's look: bolts along the path at a few heights, from the ground up to just over it, and upright ones
    // every few metres between them.
    private static void DrawWall(Vector3 from, Vector3 to)
    {
        var o = new FxOptions { Duration = CleaveSeconds };
        foreach (float up in WallRows)
        {
            o.Target = to + Vector3.up * up;
            Fx.Play("arc", from + Vector3.up * up, o);
        }
        int posts = Mathf.Clamp(Mathf.RoundToInt(Vector3.Distance(from, to) / WallPostMeters), 1, WallMostPosts);
        for (int i = 0; i <= posts; i++)
        {
            var at = Vector3.Lerp(from, to, i / (float)posts);
            Fx.Play("arc", at + Vector3.up * WallRows[0], new FxOptions { Target = at + Vector3.up * WallRows[WallRows.Length - 1], Duration = CleaveSeconds, Silent = true });
        }
    }

    private static readonly float[] WallRows = { -1.3f, -0.5f, 0.3f };
    private const float WallPostMeters = 4f;
    private const int WallMostPosts = 6;

    public static void Tick()
    {
        if (Walls.Count == 0 || Time.time < _nextWallLook) return;
        float now = Time.time;
        _nextWallLook = now + CleaveLook;
        for (int i = Walls.Count - 1; i >= 0; i--)
        {
            var w = Walls[i];
            if (now > w.Until || w.Tool == null)
            {
                Walls.RemoveAt(i);
                continue;
            }
            var mid = (w.From + w.To) * 0.5f;
            foreach (var creature in Targets.Near(mid, Vector3.Distance(w.From, w.To) * 0.5f + CleaveReach, 3f))
            {
                if (creature == null || w.Hit.Contains(creature.Identifier)) continue;
                // Measured across the ground; then from the ground up to just over the path.
                var at = Targets.AimAt(creature);
                var flat = w.To - w.From;
                flat.y = 0f;
                float along = flat.sqrMagnitude < 0.01f ? 0f : Mathf.Clamp01(Vector3.Dot(new Vector3(at.x - w.From.x, 0f, at.z - w.From.z), flat) / flat.sqrMagnitude);
                var nearest = Vector3.Lerp(w.From, w.To, along);
                if (new Vector2(at.x - nearest.x, at.z - nearest.z).sqrMagnitude > CleaveReach * CleaveReach
                    || at.y < nearest.y - CleaveBelow || at.y > nearest.y + CleaveAbove) continue;
                var health = creature.GetComponentInChildren<HealthObject>();
                if (health == null || health.Health <= 0f || health is PlayerHealth) continue;
                w.Hit.Add(creature.Identifier);
                float damage = w.Damage * Conduction.Damage(creature, at);
                Core.Guard("thunder cleave", () => health.DetectImpact(new ImpactHitWithTool(w.Tool, ImpactType.Explosive, null, default, damage, damage, 1f, 1f)));
                Stun.Hit(creature, Config.StunSeconds);
                Fx.Play("sparks", at);
                if (Config.Debug) Core.Log.Msg($"{creature.SafeName} crossed {w.By?.OwnerName}'s lightning wall: {damage:F2} before armour.");
            }
        }
    }

    // Heimdall's sight: who's within SightMeters of a rank II Hofund's holder, sent to them every SightSeconds (Wire
    // Sight); their game marks each through walls until the next.
    private const float SightMeters = 40f, SightSeconds = 0.5f;
    private static readonly StringBuilder Ids = new();
    private static int _count;

    public static void Sight(Player holder, Pickup hofund, ref float next, ref int seen)
    {
        float now = Time.time;
        if (now < next || holder.PlayerController is not { } pc || Store.Of(hofund) is not { Rank: >= 2 }) return;
        next = now + SightSeconds;
        var at = pc.Head.position;
        Ids.Clear();
        _count = 0;
        foreach (var creature in Targets.Near(at, SightMeters, SightMeters))
            Add(creature.Identifier);
        foreach (var p in Player.AllPlayers)
            if (p is Player other && other != holder && other.PlayerController is { IsAlive: true } opc && opc.Entity != null
                && (opc.Head.position - at).sqrMagnitude <= SightMeters * SightMeters) Add(opc.Entity.Identifier, player: true);
        Wire.Send(holder, WireKind.Sight, 0, true, Ids.ToString());
        if (Config.Debug && _count != seen) Core.Log.Msg($"{holder.UserInfo?.Username} sees {_count} through Hofund.");
        seen = _count;
    }

    // Players' ids carry a P, so their game marks them in another colour.
    private static void Add(uint id, bool player = false)
    {
        if (Ids.Length > 900) return;
        _count++;
        if (Ids.Length > 0) Ids.Append(',');
        if (player) Ids.Append('P');
        Ids.Append(id.ToString(CultureInfo.InvariantCulture));
    }

    // Rally: the player the blade points at (within RallyCone, in sight, as far as can be seen), or null.
    private const float RallyCone = 4f, RallyRange = 1000f;

    public static Player Rallied(Player holder, Vector3 from, Vector3 dir)
    {
        Player best = null;
        float nearest = float.MaxValue;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player other || other == holder || other.PlayerController is not { IsAlive: true } pc) continue;
            var to = pc.Head.position - from;
            float d = to.magnitude;
            if (d > RallyRange || d < 1f || Vector3.Angle(dir, to) > RallyCone || d >= nearest) continue;
            if (!Flight.Sees(from, pc.Head.position, Physics.DefaultRaycastLayers)) continue;
            best = other;
            nearest = d;
        }
        return best;
    }

}
