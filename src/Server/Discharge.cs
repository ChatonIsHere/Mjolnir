using System.Globalization;
using Alta.Impact;
using UnityEngine;

namespace Runeforged;

// The true Mjolnir's stream: charged and held, the trigger sends lightning at the nearest creature where the hand
// points, draining as fast as it charged. The client only reports the trigger; the server decides the rest.
internal static class Discharge
{
    private const float HitSeconds = 0.2f;

    public static void Start() => Wire.FromClient += (player, m) =>
    {
        if ((WireKind)m.Kind != WireKind.Fire || player?.UserInfo == null) return;
        var b = Hammers.OfEntity(m.Entity);
        if (b == null || b.Trial || b.Owner != player.UserInfo.Identifier) return;
        // Stormbreaker: the trigger held on an empty hand turns the next call into the Bifrost (Recall.Trigger).
        if (b.Stormbreaker)
        {
            bool was = b.TriggerHeld;
            b.TriggerHeld = m.On && !Weight.HeldBy(b, b.Owner);
            if (was && !b.TriggerHeld) b.TriggerLetGoAt = Time.time;
            if (m.On) Core.Log.Msg($"{b.OwnerName} holds the trigger for Stormbreaker's Bifrost{(b.TriggerHeld ? "" : " (ignored: it's in their hand)")}.");
            else if (was) Core.Log.Msg($"{b.OwnerName} let go of the trigger for Stormbreaker's Bifrost.");
            return;
        }
        Set(b, player, m.On);
    };

    // Trigger down or up on the hammer, by its owner (the console's way in too).
    public static void Set(Bound b, Player player, bool on)
    {
        if (!on)
        {
            Stop(b);
            return;
        }
        if (b.Firing) return;
        var hand = HandOn(b, player);
        string no = !Tassel.IsTrueMjolnir(b) ? "it isn't the true Mjolnir" : !b.Overcharged ? "it has no Thor charge"
            : b.Flying ? "it's flying" : hand == null ? "it isn't in their hand" : null;
        if (no != null)
        {
            Core.Log.Msg($"{b.OwnerName} pulled the trigger on their hammer, but {no}.");
            return;
        }
        b.FireHand = hand;
        b.Firing = true;
        b.NextStreamHit = 0f;
        Core.Log.Msg($"{b.OwnerName} streams lightning from the true Mjolnir ({b.Overcharge:P0} charged).");
    }

    public static void Stop(Bound b)
    {
        if (!b.Firing) return;
        b.Firing = false;
        b.FireHand = null;
        if (b.Entity != null) Wire.SendToAll(WireKind.Stream, b.Entity.Identifier, false);
    }

    public static void Tick(Bound b, float dt)
    {
        if (!b.Firing) return;
        var hand = b.FireHand;
        if (!b.Overcharged || b.Flying || hand == null || !Holding(hand, b))
        {
            Stop(b);
            return;
        }
        // From rank II it drains slower.
        b.Overcharge -= dt * b.ChargeRate / Mathf.Max(0.1f, Config.OverchargeBuildSeconds) * (b.Rank >= 2 ? StreamDrainII : 1f);
        b.OverchargedUntil = Time.time + Config.OverchargeSeconds;
        if (b.Overcharge <= 0f)
        {
            // Spent: EndOvercharge only ends a charge that's still there, so it's left a hair above nothing to end.
            b.Overcharge = 0.001f;
            Stop(b);
            Stormcall.EndOvercharge(b);
            return;
        }
        Stormcall.SendCharge(b);
        float now = Time.time;
        if (now < b.NextStreamHit) return;
        b.NextStreamHit = now + HitSeconds;
        var from = HeadPoint(b);
        var way = hand.transform.forward;
        var t = Targets.Find(b, from, way, b.Flight, Config.StreamRangeMeters * Storm.Reach, Config.StreamConeDegrees);
        string to;
        if (t != null && t.Alive)
        {
            to = t.Id.ToString(CultureInfo.InvariantCulture);
            float damage = b.Tool != null ? b.Tool.Damage * Blast.HeadDamage(b) * Config.StreamDamagePerSecond * HitSeconds * Storm.Boost
                * Conduction.Damage(t.Entity?.PrefabRoot ?? t.Entity, t.Aim) : 0f;
            if (damage > 0f && t.Health != null)
                Core.Guard("stream hit", () => t.Health.DetectImpact(new ImpactHitWithTool(b.Tool, ImpactType.Explosive, null, default, damage, damage, 1f, 1f)));
            // From rank II it forks on from there to the nearest other creature within ForkMeters, at ForkShare.
            if (b.Rank >= 2 && Fork(b, t, damage * ForkShare) is { } fork) to += "|" + fork.Id.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            // Into the air, as far as the cone reaches or the first thing solid.
            float reach = Config.StreamRangeMeters * Storm.Reach;
            if (Physics.Raycast(from, way, out var hit, reach, Avoidance.SolidFor(b), QueryTriggerInteraction.Ignore)) reach = hit.distance;
            var end = from + way * reach;
            to = string.Format(CultureInfo.InvariantCulture, "{0:F1},{1:F1},{2:F1}", end.x, end.y, end.z);
        }
        Wire.SendToAll(WireKind.Stream, b.Entity.Identifier, true, text: to);
    }

    // Mjolnir rank II: the stream's fork, from its first creature on to the nearest other one.
    private const float StreamDrainII = 0.6f, ForkMeters = 8f, ForkShare = 0.6f;
    private static uint _lastFork;

    private static Target Fork(Bound b, Target first, float damage)
    {
        bool added = b.Targeted.Add(first.Id);
        var t = Targets.Find(b, first.Aim, Vector3.forward, b.Flight, ForkMeters * Storm.Reach, 180f);
        if (added) b.Targeted.Remove(first.Id);
        if (t == null || !t.Alive) return null;
        if (Config.Debug && t.Id != _lastFork) Core.Log.Msg($"{b.OwnerName}'s stream forks from {first.Entity?.SafeName} to {t.Entity?.SafeName}.");
        _lastFork = t.Id;
        if (damage > 0f && t.Health != null)
            Core.Guard("stream fork", () => t.Health.DetectImpact(new ImpactHitWithTool(b.Tool, ImpactType.Explosive, null, default, damage, damage, 1f, 1f)));
        return t;
    }

    // The owner's hand that holds it.
    private static Controller HandOn(Bound b, Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return null;
        foreach (var c in new[] { pc.RightController, pc.LeftController })
            if (c != null && Holding(c, b)) return c;
        return null;
    }

    private static bool Holding(Controller hand, Bound b) =>
        hand.Interactor?.InteractingWith is Pickup p && (p == b.Pickup || p.CraftingPart?.GetTopLevel()?.Pickup == b.Pickup);

    private static Vector3 HeadPoint(Bound b) =>
        Recipes.Parts(b.Pickup, b.Recipe, out var head, out _) && head != null ? head.transform.position : b.Body.worldCenterOfMass;
}
