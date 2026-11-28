using System.Collections.Generic;
using Alta.Intelligence;
using Alta.Networking;
using Alta.Networking.Servers;
using UnityEngine;

namespace Mjolnir;

// Creatures a hammer can lock onto, kept as they spawn on the server. Gone ones are dropped as the list is scanned.
internal static class Targets
{
    private sealed class Creature
    {
        public int Id;
        public Agent Agent;
        public NetworkEntity Entity;
        public HealthObject Health;
        public Collider Collider;
    }

    private static readonly List<Creature> Creatures = new();
    private static readonly HashSet<int> Known = new();
    private static int _mask = -1;
    private static bool _scanned;

    public static int Count => Creatures.Count;

    private static int Mask => _mask != -1 ? _mask : _mask = LayerMask.GetMask("Default", "Terrain");

    public static void Spawned(Agent agent) => Core.Guard("creature spawned", () => Add(agent));

    private static void Add(Agent agent)
    {
        if (agent == null || !Known.Add(agent.GetInstanceID())) return;
        var health = agent.HealthObject;
        if (health == null)
        {
            Known.Remove(agent.GetInstanceID());
            return;
        }
        Creatures.Add(new Creature
        {
            Id = agent.GetInstanceID(),
            Agent = agent,
            Entity = health.Entity,
            Health = health,
            Collider = health.GetComponentInChildren<Collider>() ?? agent.GetComponentInChildren<Collider>(),
        });
    }

    // Creatures spawned before the mod's patch: once, the first time a hammer looks.
    private static void ScanOnce()
    {
        if (_scanned) return;
        _scanned = true;
        foreach (var agent in Object.FindObjectsOfType<Agent>()) Add(agent);
    }

    // The best target ahead of a flying hammer, or null. Skips anything already targeted this throw.
    public static Target Find(Bound b, Vector3 from, Vector3 direction, FlightProfile profile)
    {
        ScanOnce();
        float range = profile.HomingRangeMeters;
        Target best = null;
        float bestDistance = float.MaxValue;
        for (int i = Creatures.Count - 1; i >= 0; i--)
        {
            var c = Creatures[i];
            if (c.Agent == null || c.Entity == null || c.Entity.IsBeingDestroyed)
            {
                Known.Remove(c.Id);
                Creatures[i] = Creatures[Creatures.Count - 1];
                Creatures.RemoveAt(Creatures.Count - 1);
                continue;
            }
            if (c.Health.Health <= 0f || b.Targeted.Contains(c.Entity.Identifier)) continue;
            var aim = c.Collider != null ? c.Collider.bounds.center : c.Entity.transform.position;
            if (Ahead(from, direction, aim, range, profile, c.Entity, out float d) && d < bestDistance)
            {
                bestDistance = d;
                best ??= new Target();
                best.Id = c.Entity.Identifier;
                best.Entity = c.Entity;
                best.Health = c.Health;
                best.Collider = c.Collider;
                best.Player = null;
            }
        }
        if (Pvp)
        {
            foreach (var p in Player.AllPlayers)
            {
                if (p is not Player player || player.UserInfo == null || player.UserInfo.Identifier == b.Owner) continue;
                var pc = player.PlayerController;
                if (pc == null || !pc.IsAlive || pc.Entity == null || b.Targeted.Contains(pc.Entity.Identifier)) continue;
                var aim = pc.Head.position - Vector3.up * 0.4f;
                if (Ahead(from, direction, aim, range, profile, pc.Entity, out float d) && d < bestDistance)
                {
                    bestDistance = d;
                    best ??= new Target();
                    best.Id = pc.Entity.Identifier;
                    best.Entity = pc.Entity;
                    best.Health = pc.Health;
                    best.Collider = null;
                    best.Player = player;
                }
            }
        }
        return best;
    }

    public static bool Pvp => ServerHandler.Current?.ServerConfig?.Settings?.IsPVPEnabled ?? false;

    // In range, within the cone ahead and in sight. The cone is narrow sideways, so it never swerves off to one side,
    // and wider up and down, so a throw with a natural arc still finds what it was aimed at.
    private static bool Ahead(Vector3 from, Vector3 direction, Vector3 aim, float range, FlightProfile profile,
        NetworkEntity target, out float distance)
    {
        var to = aim - from;
        distance = to.magnitude;
        if (distance > range || distance < 0.3f) return false;
        var flatTo = new Vector2(to.x, to.z);
        var flatDir = new Vector2(direction.x, direction.z);
        if (flatTo.sqrMagnitude < 0.0001f || flatDir.sqrMagnitude < 0.0001f) return false;
        if (Vector2.Angle(flatDir, flatTo) > profile.HomingConeDegrees) return false;
        float pitchTo = Mathf.Atan2(to.y, flatTo.magnitude) * Mathf.Rad2Deg;
        float pitchDir = Mathf.Atan2(direction.y, flatDir.magnitude) * Mathf.Rad2Deg;
        if (Mathf.Abs(pitchTo - pitchDir) > profile.HomingVerticalDegrees) return false;
        return Clear(from, aim, target);
    }

    // Nothing solid between the two points but the target itself.
    public static bool Clear(Vector3 from, Vector3 to, NetworkEntity target)
    {
        if (!Physics.Linecast(from, to, out var hit, Mask, QueryTriggerInteraction.Ignore)) return true;
        if (target == null) return false;
        var hitEntity = hit.collider.GetComponentInParent<NetworkEntity>();
        return hitEntity != null && hitEntity.PrefabRoot == target.PrefabRoot;
    }
}
