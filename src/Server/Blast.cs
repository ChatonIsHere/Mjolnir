using System;
using System.Collections.Generic;
using Alta.Impact;
using UnityEngine;

namespace Mjolnir;

// An overcharged hammer's impact: an Explosive blast round the point, wider and harder the more charge it built (at a
// full charge, BlastRadius and BlastDamage), credited to the thrower, through each target's
// own DetectImpact (type multipliers, armour, and PvP rules for players), the way the game's area skills do it. Never
// the owner. Fixed buffers, so it allocates nothing it keeps.
internal static class Blast
{
    private static readonly Collider[] Found = new Collider[96];
    private static readonly HashSet<HealthObject> Done = new();

    public static void Explode(Bound b, Vector3 at, HealthObject direct)
    {
        float charge = b.Overcharge;
        Binding.EndOvercharge(b);
        if (b.Tool == null) return;
        Wire.SendToAll(WireKind.Explode, b.Entity.Identifier, true);
        float radius = Mathf.Max(0.5f, Config.BlastRadius * Mathf.Lerp(0.6f, 1f, charge));
        float damage = b.Tool.Damage * HeadDamage(b) * Config.BlastDamage * Mathf.Lerp(0.4f, 1f, charge);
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
                struck++;
            }
            catch (Exception e)
            {
                Core.Log.Warning($"Blast on {health.Entity?.SafeName}: {e.Message}");
            }
        }
        Done.Clear();
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s overcharged hammer exploded ({charge:P0} charged): {damage:F2} at the centre, {struck} hit within {radius:F1} m.");
    }

    // The head's own combat damage (with its material), the best Combat impactor on the hammer.
    private static float HeadDamage(Bound b)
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
