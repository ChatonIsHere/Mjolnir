using System.Text;
using Alta.Impact;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// Stormbreaker's charged throw: where it first strikes something alive, the lightning leaps on to the nearest creature
// within JumpMeters, and on from there, up to Jumps times, each a little weaker. Half the charge goes on it, so a
// Bifrost can still follow. Clients draw the arcs from the list of who was struck (Wire Chain).
internal static class Chain
{
    private const int Jumps = 5;
    private const float JumpMeters = 7f;
    private const float Falloff = 0.85f;
    private static readonly StringBuilder Ids = new();

    public static void Strike(Bound b, NetworkEntity first, Vector3 at)
    {
        if (b.Tool == null || first == null) return;
        float charge = b.Overcharge;
        // A storm (TownRain): harder, further, and up to two more jumps.
        float damage = b.Tool.Damage * Blast.HeadDamage(b) * Config.BlastDamage * Mathf.Lerp(0.4f, 1f, charge) * Storm.Boost;
        int jumps = Jumps + Mathf.RoundToInt(2f * Storm.Strength);
        float reach = JumpMeters * Storm.Reach;
        Ids.Clear();
        Ids.Append(first.Identifier);
        // From inside the struck creature (its middle), so the sight line to the next doesn't stop on its own skin.
        var body = first.GetComponentInChildren<Collider>();
        var from = body != null ? body.bounds.center : at;
        int struck = 0, conducting = 0;
        // Conduction: from something in water, in the rain or holding metal, it leaps further.
        float leap = Conduction.Reach(first, from);
        for (int i = 0; i < jumps; i++)
        {
            // Any way round: a level direction and a 180 degree cone.
            var t = Targets.Find(b, from, Vector3.forward, b.Flight, reach * leap, 180f);
            if (t == null || t.Health == null) break;
            b.Targeted.Add(t.Id);
            var root = t.Entity?.PrefabRoot ?? t.Entity;
            float conducts = Conduction.Damage(root, t.Aim);
            leap = conducts > 1f ? Conduction.ReachX : 1f;
            if (conducts > 1f) conducting++;
            float d = damage * Mathf.Pow(Falloff, i) * conducts;
            Core.Guard("chain hit", () => t.Health.DetectImpact(new ImpactHitWithTool(b.Tool, ImpactType.Explosive, null, default, d, d, 1f, 1f)));
            Ids.Append(',').Append(t.Id);
            from = t.Aim;
            struck++;
        }
        Wire.SendToAll(WireKind.Chain, b.Entity.Identifier, true, text: Ids.ToString());
        b.Overcharge = charge * 0.5f;
        if (b.Overcharge < 0.05f) Stormcall.EndOvercharge(b);
        else Stormcall.SendCharge(b);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s Stormbreaker chained lightning through {struck} more ({conducting} conducting, {damage:F2} at first, {charge:P0} charged).");
    }
}
