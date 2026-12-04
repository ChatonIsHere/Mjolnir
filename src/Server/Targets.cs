using System.Collections.Generic;
using Alta.Intelligence;
using Alta.Networking;
using Alta.Networking.Servers;
using UnityEngine;

namespace Runeforged;

// Things a hammer can lock onto, kept as they appear on the server: creatures, and the training dummies (no AI, but
// worth practising on). Gone ones are dropped as the list is scanned, and every PruneSeconds anyway, so a server where
// nobody throws for days doesn't keep every creature that ever despawned.
internal static class Targets
{
    private sealed class Creature
    {
        public int Id;
        public NetworkEntity Entity;
        public HealthObject Health;
        public Collider Collider;
    }

    // combat_dummy, Fake Player combat_dummy, Leveling Dummy.
    private static readonly HashSet<uint> Dummies = new() { 57126, 45454, 44224 };
    private static readonly List<Creature> Creatures = new();
    private static readonly HashSet<int> Known = new();
    private static int _mask = -1;
    private static bool _scanned;
    private const float PruneSeconds = 15f;
    private static float _nextPrune;

    public static int Count => Creatures.Count;

    private static readonly List<NetworkEntity> NearList = new();

    // Living creatures (and dummies) within radius of a point, flat, and height above or below it. The list is reused.
    public static List<NetworkEntity> Near(Vector3 at, float radius, float height)
    {
        ScanOnce();
        NearList.Clear();
        foreach (var c in Creatures)
        {
            if (c.Health == null || c.Entity == null || c.Entity.IsBeingDestroyed || c.Health.Health <= 0f) continue;
            var d = c.Entity.transform.position - at;
            if (Mathf.Abs(d.y) > height) continue;
            d.y = 0f;
            if (d.sqrMagnitude <= radius * radius) NearList.Add(c.Entity.PrefabRoot ?? c.Entity);
        }
        return NearList;
    }

    private static int Mask => _mask != -1 ? _mask : _mask = LayerMask.GetMask("Default", "Terrain");

    public static void Spawned(Agent agent) => Core.Guard("creature spawned", () => Add(agent != null ? agent.HealthObject : null));

    // Postfix on HealthObject.Initialize: a dummy coming into the world.
    public static void HealthReady(HealthObject health)
    {
        if (IsDummy(health)) Core.Guard("dummy", () => Add(health));
    }

    private static bool IsDummy(HealthObject health) =>
        health?.Entity != null && ((health.Entity.PrefabRoot?.Prefab != null && Dummies.Contains(health.Entity.PrefabRoot.Prefab.Hash))
            || (health.Entity.Prefab != null && Dummies.Contains(health.Entity.Prefab.Hash)));

    private static void Add(HealthObject health)
    {
        if (health == null || health.Entity == null || !Known.Add(health.GetInstanceID())) return;
        Creatures.Add(new Creature
        {
            Id = health.GetInstanceID(),
            Entity = health.Entity,
            Health = health,
            Collider = ArrowSteer.BodyOf(health.Entity) ?? health.GetComponentInChildren<Collider>(),
        });
    }

    public static void Tick()
    {
        if (Time.time < _nextPrune) return;
        _nextPrune = Time.time + PruneSeconds;
        for (int i = Creatures.Count - 1; i >= 0; i--)
        {
            var c = Creatures[i];
            if (c.Health != null && c.Entity != null && !c.Entity.IsBeingDestroyed) continue;
            Known.Remove(c.Id);
            Creatures[i] = Creatures[Creatures.Count - 1];
            Creatures.RemoveAt(Creatures.Count - 1);
        }
    }

    // Things that appeared before the mod's patches: once, the first time a hammer looks.
    private static void ScanOnce()
    {
        if (_scanned) return;
        _scanned = true;
        foreach (var agent in Object.FindObjectsOfType<Agent>()) Add(agent.HealthObject);
        foreach (var health in Object.FindObjectsOfType<HealthObject>())
            if (IsDummy(health)) Add(health);
    }

    // The best target ahead of a flying hammer, or null. Skips anything already targeted this throw.
    // rangeOverride and coneOverride (degrees either way, both axes) replace the profile's when above 0.
    public static Target Find(Bound b, Vector3 from, Vector3 direction, FlightProfile profile, float rangeOverride = 0f,
        float coneOverride = 0f)
    {
        ScanOnce();
        float range = rangeOverride > 0f ? rangeOverride : profile.Range(b.Empowered);
        float cone = profile.Cone(b.Empowered), vertical = profile.Vertical(b.Empowered);
        if (Time.time < b.WideConeUntil) cone = vertical = Config.DashConeDegrees;
        if (coneOverride > 0f) cone = vertical = coneOverride;
        Target best = null;
        float bestDistance = float.MaxValue;
        for (int i = Creatures.Count - 1; i >= 0; i--)
        {
            var c = Creatures[i];
            if (c.Health == null || c.Entity == null || c.Entity.IsBeingDestroyed)
            {
                Known.Remove(c.Id);
                Creatures[i] = Creatures[Creatures.Count - 1];
                Creatures.RemoveAt(Creatures.Count - 1);
                continue;
            }
            if (c.Health.Health <= 0f || b.Targeted.Contains(c.Entity.Identifier)) continue;
            var aim = c.Collider != null ? c.Collider.bounds.center : c.Entity.transform.position;
            if (Ahead(from, direction, aim, range, cone, vertical, c.Entity, out float d) && d < bestDistance)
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
                // Only those PlayerTargets allows (by default someone already in a fight with the owner: a first hit has to be aimed).
                if (p is not Player player || player.UserInfo == null || b.Spares(player.UserInfo.Identifier) || !Foes.Targetable(b, player)) continue;
                var pc = player.PlayerController;
                // Up and about only: not downed, dead or a spirit (a downed player can't be hurt, so it would circle them).
                if (pc == null || !pc.IsAlive || !Runeforged.Recall.Playing(player) || pc.Entity == null || b.Targeted.Contains(pc.Entity.Identifier)) continue;
                var aim = pc.Head.position - Vector3.up * 0.4f;
                if (Ahead(from, direction, aim, range, cone, vertical, pc.Entity, out float d) && d < bestDistance)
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

    // The nearest living creature within a narrow cone ahead (vertical: up and down, if wider) and in sight, or null
    // (a mundane spear's aim help, guided arrows).
    public static NetworkEntity Ahead(Vector3 from, Vector3 direction, float range, float cone, float vertical = 0f, bool sight = true)
    {
        ScanOnce();
        NetworkEntity best = null;
        float bestDistance = float.MaxValue;
        foreach (var c in Creatures)
        {
            if (c.Health == null || c.Entity == null || c.Entity.IsBeingDestroyed || c.Health.Health <= 0f) continue;
            var aim = c.Collider != null ? c.Collider.bounds.center : c.Entity.transform.position;
            if (Ahead(from, direction, aim, range, cone, Mathf.Max(cone, vertical), c.Entity, out float d, sight) && d < bestDistance)
            {
                bestDistance = d;
                best = c.Entity;
            }
        }
        return best;
    }

    // Why nothing was found ahead (debug): the nearest living creature within range, its angles off the line, and sight.
    public static string Explain(Vector3 from, Vector3 direction, float range)
    {
        ScanOnce();
        Creature best = null;
        float bestDistance = range;
        foreach (var c in Creatures)
        {
            if (c.Health == null || c.Entity == null || c.Entity.IsBeingDestroyed || c.Health.Health <= 0f) continue;
            float d = (c.Entity.transform.position - from).magnitude;
            if (d < bestDistance) { bestDistance = d; best = c; }
        }
        if (best == null) return $"no creature within {range:F0} m of {Creatures.Count} known";
        var aim = best.Collider != null ? best.Collider.bounds.center : best.Entity.transform.position;
        var to = aim - from;
        float yaw = Vector2.Angle(new Vector2(direction.x, direction.z), new Vector2(to.x, to.z));
        float pitch = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg
            - Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
        string blocked = Physics.Linecast(from, aim, out var hit, Mask, QueryTriggerInteraction.Ignore) ? hit.collider.name : "nothing";
        return $"nearest {best.Entity.SafeName} {to.magnitude:F1} m, {yaw:F1} deg aside, {pitch:F1} deg up, aim {aim:F1} on {best.Collider?.name}, blocked by {blocked}";
    }

    // A creature as something to steer at (Gungnir's mark), or null if it isn't a living one known here.
    public static Target Of(NetworkEntity entity)
    {
        foreach (var c in Creatures)
            if (c.Entity == entity && c.Health != null && c.Health.Health > 0f)
                return new Target { Id = entity.Identifier, Entity = entity, Health = c.Health, Collider = c.Collider };
        return null;
    }

    // Where to aim at a creature: its body's middle.
    public static Vector3 AimAt(NetworkEntity entity)
    {
        foreach (var c in Creatures)
            if (c.Entity == entity) return c.Collider != null ? c.Collider.bounds.center : entity.transform.position;
        return entity.transform.position;
    }

    // In range, within the cone ahead and in sight. The cone is narrow sideways, so it never swerves off to one side,
    // and wider up and down, so a throw with a natural arc still finds what it was aimed at.
    private static bool Ahead(Vector3 from, Vector3 direction, Vector3 aim, float range, float cone, float vertical,
        NetworkEntity target, out float distance, bool sight = true)
    {
        var to = aim - from;
        distance = to.magnitude;
        if (distance > range || distance < 0.3f) return false;
        var flatTo = new Vector2(to.x, to.z);
        var flatDir = new Vector2(direction.x, direction.z);
        if (flatTo.sqrMagnitude < 0.0001f || flatDir.sqrMagnitude < 0.0001f) return false;
        if (Vector2.Angle(flatDir, flatTo) > cone) return false;
        float pitchTo = Mathf.Atan2(to.y, flatTo.magnitude) * Mathf.Rad2Deg;
        float pitchDir = Mathf.Atan2(direction.y, flatDir.magnitude) * Mathf.Rad2Deg;
        if (Mathf.Abs(pitchTo - pitchDir) > vertical) return false;
        return !sight || Clear(from, aim, target);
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
