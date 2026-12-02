using System;
using System.Collections.Generic;
using Alta.Impact;
using UnityEngine;

namespace Mjolnir;

// An overcharged hammer's impact: an Explosive blast, wider and harder with more charge, through each target's own
// DetectImpact (armour, PvP rules), never hurting the owner. Also the WarHammer's sweep.
internal static class Blast
{
    private static readonly Collider[] Found = new Collider[96];
    private static readonly HashSet<HealthObject> Done = new();

    // A charged hammer striking something alive: Stormbreaker chains its lightning (once a throw), any other blasts.
    public static void Charged(Bound b, Vector3 at, HealthObject direct, Alta.Networking.NetworkEntity target)
    {
        if (!b.Stormbreaker) Explode(b, at, direct);
        else if (!b.Chained)
        {
            b.Chained = true;
            Chain.Strike(b, target, at);
        }
    }

    public static void Explode(Bound b, Vector3 at, HealthObject direct)
    {
        float charge = b.Overcharge;
        Binding.EndOvercharge(b);
        if (b.Tool == null) return;
        Wire.SendToAll(WireKind.Explode, b.Entity.Identifier, true);
        // A storm (TownRain) makes it bigger and harder.
        float radius = Mathf.Max(0.5f, Config.BlastRadius * Mathf.Lerp(0.6f, 1f, charge) * Storm.Reach
            * (b.Recipe.Handle.Kind == HandleKind.Metal ? 1.1f : 1f) * (b.Recipe.Head.Kind == HeadKind.Maul ? 1.25f : 1f));
        float damage = b.Tool.Damage * HeadDamage(b) * Config.BlastDamage * Mathf.Lerp(0.4f, 1f, charge) * Storm.Boost;
        int n = Physics.OverlapSphereNonAlloc(at, radius, Found, ~0, QueryTriggerInteraction.Ignore);
        int struck = 0;
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            if (c == null) continue;
            var detector = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<ImpactDetector>() : null;
            if (detector == null) detector = c.GetComponentInParent<ImpactDetector>();
            if (detector == null || !detector.HasHealth) continue;
            var health = detector.HealthTarget;
            if (health == null || !health.enabled || health.Health <= 0f) continue;
            if (health is PlayerHealth ph && ph.Player?.NetworkPlayer?.UserInfo is { } victim && b.Spares(victim.Identifier)) continue;
            if (!Done.Add(health)) continue;
            float t = Mathf.Clamp01(Vector3.Distance(c.bounds.ClosestPoint(at), at) / radius);
            float effectiveness = Mathf.Lerp(1f, Mathf.Clamp01(Config.BlastEdge), t);
            var hit = new ImpactHitWithTool(b.Tool, ImpactType.Explosive, null, default, damage, damage, 1f, effectiveness);
            try
            {
                health.DetectImpact(hit);
                Foes.Hurt(b, health);
                struck++;
                // Thrown outward from the centre: harder the more charge, less further out.
                var root = health.Entity?.PrefabRoot ?? health.Entity;
                if (root != null) Knockback.Push(b, root, root.transform.position - at, Config.BlastKnockbackMeters * charge * (1f - t));
            }
            catch (Exception e)
            {
                Core.Log.Warning($"Blast on {health.Entity?.SafeName}: {e.Message}");
            }
        }
        Done.Clear();
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s overcharged hammer exploded ({charge:P0} charged): {damage:F2} at the centre, {struck} hit within {radius:F1} m.");
    }

    // A spinning WarHammer's sweep: every living thing within radius it hasn't hit this throw gets a Blunt hit, as
    // hard as a direct one. Each is then passed through, like a direct hit.
    public static void Sweep(Bound b, Vector3 at, float radius)
    {
        if (b.Tool == null) return;
        int n = Physics.OverlapSphereNonAlloc(at, radius, Found, ~0, QueryTriggerInteraction.Ignore);
        Done.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            if (c == null) continue;
            var detector = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<ImpactDetector>() : null;
            if (detector == null) detector = c.GetComponentInParent<ImpactDetector>();
            if (detector == null || !detector.HasHealth) continue;
            var health = detector.HealthTarget;
            if (health == null || !health.enabled || health.Health <= 0f || !Done.Add(health)) continue;
            if (health is PlayerHealth ph && (ph.Player?.NetworkPlayer?.UserInfo is not { } victim || b.Spares(victim.Identifier)
                || !Targets.Pvp)) continue;
            var root = health.Entity?.PrefabRoot ?? health.Entity;
            if (root == null || b.Targeted.Contains(root.Identifier)) continue;
            float damage = b.Tool.Damage * HeadDamage(b) * Flight.DistanceMultiplier(b);
            var hit = new ImpactHitWithTool(b.Tool, ImpactType.Blunt, null, default, damage, damage, 1f, 1f);
            try
            {
                health.DetectImpact(hit);
                Foes.Hurt(b, health);
            }
            catch (Exception e)
            {
                Core.Log.Warning($"Sweep on {root.SafeName}: {e.Message}");
                continue;
            }
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s spinning hammer swept {root.SafeName} after {b.Distance:F1} m: {damage:F2} before armour.");
            // Swept aside, out from its path.
            var v = b.Body.velocity;
            var off = root.transform.position - at;
            var aside = v.sqrMagnitude > 0.01f ? off - Vector3.Project(off, v) : off;
            Knockback.Push(b, root, aside.sqrMagnitude > 0.01f ? aside : v, Knockback.Meters(b));
            Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
            Flight.Struck(b, root);
            // The blast shares these buffers: the rest of this sweep is dropped (the blast has them anyway).
            if (b.Overcharged)
            {
                for (int k = i + 1; k < n; k++) Found[k] = null;
                Charged(b, c.bounds.center, health, root);
                break;
            }
            if (!b.Flying)
            {
                for (int k = i + 1; k < n; k++) Found[k] = null;
                break;
            }
        }
        Done.Clear();
    }

    // The head's own combat damage (with its material), the best Combat impactor on the hammer.
    public static float HeadDamage(Bound b)
    {
        float best = 0f;
        foreach (var set in b.Tool.ImpactorsPerCollider.Values)
            foreach (var impactor in set)
            {
                if (impactor == null || impactor.HealthDamageModifier <= best) continue;
                foreach (var channel in impactor.Channels)
                    if (channel != null && channel.name.IndexOf("Combat", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        best = impactor.HealthDamageModifier;
                        break;
                    }
            }
        return best > 0f ? best : 0.8f;
    }
}
