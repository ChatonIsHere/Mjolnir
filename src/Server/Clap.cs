using System;
using System.Collections.Generic;
using Alta.Impact;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Thunderclap: a charged hammer slammed down into the ground in its owner's hand, or a Thor flight landing with a
// charge, lets it all out as a shockwave along the ground. Everything alive in the ring is hit, thrown outward and
// stunned (the kinds that can be); bigger and harder with more charge, and in a storm. Players only as PlayerTargets
// allows, never the hammer's own people.
internal static class Clap
{
    // How often the head's speed is measured (the server sees the hand at network rate, so not every step), how far
    // below the head's middle the ground must be, and how high above or below the ring something can be and be hit.
    private const float SampleSeconds = 0.05f, GroundMeters = 0.35f, RingHeight = 2.5f, Cooldown = 1f;
    private static readonly Collider[] Found = new Collider[96];
    private static readonly HashSet<HealthObject> Done = new();
    private static readonly RaycastHit[] Hits = new RaycastHit[8];

    // Each physics step for a bound hammer: charged, in its owner's hand, its head coming down hard onto the ground.
    public static void Tick(Bound b)
    {
        float now = Time.time;
        if (!b.Overcharged || b.Stormbreaker || now < b.NextClap || !Weight.HeldBy(b, b.Owner)
            || !Recipes.Parts(b.Pickup, b.Recipe, out var head, out _))
        {
            b.ClapAt = 0f;
            return;
        }
        if (now < b.ClapAt + SampleSeconds) return;
        var at = head.transform.position;
        float down = b.ClapAt > 0f ? (b.ClapHead.y - at.y) / (now - b.ClapAt) : 0f;
        b.ClapHead = at;
        b.ClapAt = now;
        if (down >= Config.ClapSpeed && Ground(b, at, out var point)) Go(b, point);
    }

    // The ground just under the head: something solid that doesn't move.
    private static bool Ground(Bound b, Vector3 from, out Vector3 point)
    {
        point = default;
        int n = Physics.RaycastNonAlloc(from + Vector3.up * 0.1f, Vector3.down, Hits, GroundMeters + 0.1f, Avoidance.SolidFor(b),
            QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider == null || h.collider.attachedRigidbody != null || h.distance >= best) continue;
            best = h.distance;
            point = h.point;
        }
        return best < float.MaxValue;
    }

    // Lets the hammer's whole charge out as a ring centred here.
    public static void Go(Bound b, Vector3 at)
    {
        float charge = b.Overcharge;
        if (charge <= 0f || b.Tool == null) return;
        Stormcall.EndOvercharge(b);
        b.NextClap = Time.time + Cooldown;
        float radius = Mathf.Max(1f, Config.ClapRadius * Mathf.Lerp(0.5f, 1f, charge) * Storm.Reach);
        float damage = b.Tool.Damage * Blast.HeadDamage(b) * Config.ClapDamage * Mathf.Lerp(0.4f, 1f, charge) * Storm.Boost;
        Fx.Play("shockwave", at + Vector3.up * 0.05f, new FxOptions { Scale = radius / 3f });
        Wire.SendToAll(WireKind.Slam, b.Entity.Identifier, true, level: 2);
        int n = Physics.OverlapSphereNonAlloc(at, radius, Found, ~0, QueryTriggerInteraction.Ignore);
        int struck = 0, stunned = 0;
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            if (c == null || Mathf.Abs(c.bounds.center.y - at.y) > RingHeight + c.bounds.extents.y) continue;
            var detector = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<ImpactDetector>() : null;
            if (detector == null) detector = c.GetComponentInParent<ImpactDetector>();
            if (detector == null || !detector.HasHealth) continue;
            var health = detector.HealthTarget;
            if (health == null || !health.enabled || health.Health <= 0f || Foes.Shielded(b, health) || !Done.Add(health)) continue;
            float t = Mathf.Clamp01(Vector3.Distance(c.bounds.ClosestPoint(at), at) / radius);
            var hit = new ImpactHitWithTool(b.Tool, ImpactType.Blunt, null, default, damage, damage, 1f, Mathf.Lerp(1f, 0.4f, t));
            try
            {
                health.DetectImpact(hit);
                Foes.Hurt(b, health);
                struck++;
                var root = health.Entity?.PrefabRoot ?? health.Entity;
                if (root == null) continue;
                Knockback.Push(b, root, root.transform.position - at, Config.ClapKnockbackMeters * charge * (1f - t));
                if (Stun.Hit(root, Config.ClapStunSeconds * Mathf.Lerp(0.5f, 1f, charge))) stunned++;
            }
            catch (Exception e)
            {
                Core.Log.Warning($"Thunderclap on {health.Entity?.SafeName}: {e.Message}");
            }
        }
        Done.Clear();
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s Thunderclap ({charge:P0} charged): {damage:F2} at the centre, {struck} hit and {stunned} stunned within {radius:F1} m.");
    }
}
