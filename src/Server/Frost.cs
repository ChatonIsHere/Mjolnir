using System.Collections.Generic;
using Alta.Networking;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Ullr's Bow. Winter's arrows: where its arrow hits, a frost circle lingers for FrostSeconds and slows the creatures in
// it (their walking power cut), the ones it lands on for FrostSeconds, any that walk in while they're in it and a moment
// after; from rank II the circle is wider and small creatures it lands on freeze solid (stunned, rimed) for a moment. Ullr's
// hunt (rank III): a creature hit leaves a trail only its archer sees, for HuntSeconds.
internal static class Frost
{
    private const float Radius = 2.5f, RadiusII = 4f, FrostSeconds = 4f, Slow = 0.4f, FreezeMostSize = 1.6f, FreezeSeconds = 1.5f, HuntSeconds = 30f,
        AfterSeconds = 1f;
    private static readonly Color Ice = new(0.7f, 0.9f, 1f, 1f);

    private sealed class Slowed
    {
        public Alta.Pathfinding.Walker Walker;
        public float Power, Until;
    }

    private static readonly Dictionary<uint, Slowed> Cold = new();
    private static readonly List<(Vector3 at, float radius, float until)> Circles = new();
    private static readonly Dictionary<uint, float> Hunted = new();
    private static readonly List<uint> Done = new();
    private static float _next;

    public static int Count => Cold.Count + Hunted.Count + Circles.Count;

    public static void At(Vector3 point, Player archer, int rank)
    {
        float r = rank >= 2 ? RadiusII : Radius, now = Time.time;
        Fx.Play("frost-burst", point, new FxOptions { Scale = r / Radius });
        Fx.Play("rune-circle", point + Vector3.up * 0.05f, new FxOptions { Pattern = "frost", Duration = FrostSeconds, Scale = r / 2f, Color = Ice });
        Circles.Add((point, r, now + FrostSeconds));
        int slowed = 0;
        foreach (var creature in Targets.Near(point, r, 3f))
        {
            if (creature == null) continue;
            if (Chill(creature, now + FrostSeconds)) slowed++;
            if (rank >= 2 && Knockback.Size(creature) <= FreezeMostSize && Stun.Hit(creature, FreezeSeconds))
                Fx.Play("aura", creature.transform.position, new FxOptions { FollowEntity = creature.Identifier, Duration = FreezeSeconds, Color = Ice });
        }
        if (Config.Debug) Core.Log.Msg($"{archer?.UserInfo?.Username}'s Winter's arrow: a frost circle {r:F1} m across slows {slowed}.");
    }

    // Slowed until then (or later, if it already is). False if it doesn't walk.
    private static bool Chill(NetworkEntity creature, float until)
    {
        var agent = Stun.AgentOf(creature);
        if (agent == null || !agent.HasWalker) return false;
        if (!Cold.TryGetValue(creature.Identifier, out var s))
        {
            Cold[creature.Identifier] = s = new Slowed { Walker = agent.Walker, Power = agent.Walker.Power };
            agent.Walker.Power = s.Power * Slow;
        }
        s.Until = Mathf.Max(s.Until, until);
        return true;
    }

    public static void Hunt(Player archer, NetworkEntity creature)
    {
        float now = Time.time;
        if (archer == null || (Hunted.TryGetValue(creature.Identifier, out float until) && now < until)) return;
        Hunted[creature.Identifier] = now + HuntSeconds;
        Fx.PlayFor(archer, "trail", creature.transform.position, new FxOptions { FollowEntity = creature.Identifier, Duration = HuntSeconds, Color = Ice });
        if (Config.Debug) Core.Log.Msg($"{archer.UserInfo?.Username} hunts {creature.SafeName} (Ullr's hunt).");
    }

    public static void Tick(float now)
    {
        if (Count == 0 || now < _next) return;
        _next = now + 0.25f;
        for (int i = Circles.Count - 1; i >= 0; i--)
        {
            var (at, radius, until) = Circles[i];
            if (now >= until)
            {
                Circles.RemoveAt(i);
                continue;
            }
            foreach (var creature in Targets.Near(at, radius, 3f))
                if (creature != null) Chill(creature, now + AfterSeconds);
        }
        foreach (var kv in Cold)
            if (now >= kv.Value.Until || kv.Value.Walker == null) Done.Add(kv.Key);
        foreach (var id in Done)
        {
            var s = Cold[id];
            if (s.Walker != null) s.Walker.Power = s.Power;
            Cold.Remove(id);
        }
        Done.Clear();
        foreach (var kv in Hunted)
            if (now >= kv.Value) Done.Add(kv.Key);
        foreach (var id in Done) Hunted.Remove(id);
        Done.Clear();
    }
}
