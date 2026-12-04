using System;
using System.Collections.Generic;
using Alta.Impact;
using HarmonyLib;
using UnityEngine;

namespace Runeforged;

// What the server does with hits: a flying bound hammer hits harder, once per creature per throw.
internal static class Hits
{
    private static readonly AccessTools.FieldRef<ImpactDetector, Dictionary<ImpactTool, float>> Cooldowns =
        AccessTools.FieldRefAccess<ImpactDetector, Dictionary<ImpactTool, float>>("hitCooldowns");
    private static readonly AccessTools.FieldRef<PowerStrike, float> StrikeMultiplier =
        AccessTools.FieldRefAccess<PowerStrike, float>("damageMultiplier");
    private static readonly AccessTools.FieldRef<PowerHit, float[]> HitMultipliers =
        AccessTools.FieldRefAccess<PowerHit, float[]>("damageModifierPerLevel");
    private static readonly Action<PlayerProgressionManager, bool> LevelUpEffect =
        AccessTools.MethodDelegate<Action<PlayerProgressionManager, bool>>(
            AccessTools.Method(typeof(PlayerProgressionManager), "OnLeveledUp"));

    private const float EdgeDamage = 1.15f;

    // Rune edge: an enchanted sword in the hand it's attuned to hits creatures harder, with a spark (and a legendary's
    // rank on top).
    private static void Edge(ImpactDetector detector, ImpactHitWithTool hit, Pickup pickup)
    {
        if (detector.HealthTarget is null or PlayerHealth) return;
        var top = pickup.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
        if (Store.Of(top) is not { IsSword: true, Attuned: true } sword || !Weight.HeldByAny(top, sword.Owner)) return;
        var holder = Weight.Holder(top);
        if (holder == null || !Skills.CanUse(holder, Metals.DefOf(sword, null))) return;
        hit.Multipliers *= EdgeDamage * Legends.Damage(sword.Rank);
        Runeworks.Fx.Play("sparks", hit.Point, new Runeworks.FxOptions { Scale = 0.4f, Duration = 0.4f, Color = new Color(0.6f, 0.85f, 1f, 1f) });
        RuneMarks.Flare(top, Futhark.Sowilo);
        if (Config.Debug) Core.Log.Msg($"{sword.OwnerName} swings {sword.What}: its rune edge bites.");
    }

    // Prefix on ImpactDetector.OnToolHit, before the cooldown and the damage. False swallows the hit.
    public static bool ToolHit(ImpactDetector __instance, ImpactHitWithTool impactWithTool)
    {
        try
        {
            var tool = impactWithTool?.Tool;
            if (tool == null || !tool.HasPickup || tool.Pickup == null) return true;
            if (Cooldowns(__instance).TryGetValue(tool, out float until) && Time.realtimeSinceStartup < until) return true;
            if (Lightforge.Count > 0) Lightforge.Boost(__instance, impactWithTool);
            Rites.Hit(__instance, impactWithTool);
            if (Archery.Count > 0) Archery.Hit(__instance, impactWithTool);
            if (Practice.Count > 0) Practice.Arrow(__instance, impactWithTool);
            var pickup = tool.Pickup;
            if (pickup.IsInteractedWith) Edge(__instance, impactWithTool, pickup);
            if (Hammers.Count == 0) return true;
            // Any player's tool hitting another player starts a fight between them (homing on players needs one).
            if (__instance.HealthTarget is PlayerHealth victim && victim.Player?.NetworkPlayer?.UserInfo is { } hurt)
                Foes.Mark(pickup.LastInteractorPlayerId, hurt.Identifier);
            var b = Hammers.Of(pickup);
            if (b == null) return true;
            // A legendary's rank: harder hits, in the hand or thrown.
            if (!b.Trial && b.Rank > 0) impactWithTool.Multipliers *= Legends.Damage(b.Rank);
            if (!b.Flying || pickup.IsInteractedWith)
            {
                if (Mining.IsPick(b)) Mining.Swung(b, __instance, impactWithTool);
                Swung(b, __instance, impactWithTool);
                return true;
            }
            return FlyingHit(b, __instance, impactWithTool);
        }
        catch (Exception e)
        {
            Core.Log.Error($"tool hit: {e}");
            return true;
        }
    }

    // A hammer in its owner's hand hitting something alive: in a storm, the true Mjolnir brings the lightning down.
    private static void Swung(Bound b, ImpactDetector detector, ImpactHitWithTool hit)
    {
        var health = detector.HealthTarget;
        if (health == null || health.Health <= 0f || !Weight.HeldBy(b, b.Owner)) return;
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName} hit {(health.Entity?.PrefabRoot ?? health.Entity)?.SafeName} with their hammer in hand.");
        // In the hand, a hit stuns if the hammer is heavy enough to knock things back, or carries a charge.
        var holder = Weight.Holder(b);
        if (b.Weight >= Config.KnockbackFromWeight || b.Overcharged || (holder != null && Charged(holder, b.Pickup, out _) != null))
            Stun.Hit(health.Entity?.PrefabRoot ?? health.Entity, Config.StunSeconds);
        Storm.Strike(b, hit.Point, health);
    }

    // A thrown or called hammer hitting something alive.
    private static bool FlyingHit(Bound b, ImpactDetector detector, ImpactHitWithTool hit)
    {
        var health = detector.HealthTarget;
        if (health == null) return true;
        if (health is PlayerHealth ph && ph.Player?.NetworkPlayer?.UserInfo is { } victim && b.Spares(victim.Identifier)) return false;
        // Once per throw: a creature it has already hit (or given up on) only gets bumped, not hit again.
        var struck = health.Entity?.PrefabRoot ?? health.Entity;
        if (struck != null && b.Targeted.Contains(struck.Identifier)) return false;
        var f = b.Flight;
        if (hit.Effectiveness < f.EffectivenessFloor) hit.Effectiveness = f.EffectivenessFloor;
        float multiplier = Flight.DistanceMultiplier(b) * Flight.ChainMultiplier(b);
        string charged = "";
        if (b.ChargedSkill != null)
        {
            multiplier *= b.ChargedMultiplier;
            charged = $", {b.ChargedSkill.name} x{b.ChargedMultiplier:F2}";
            if (b.Thrower != null) b.ChargedSkill.SendConsumed(b.Entity, b.Thrower);
            b.ChargedSkill = null;
            b.ChargedMultiplier = 1f;
        }
        hit.Multipliers *= multiplier;
        var target = health.Entity?.PrefabRoot ?? health.Entity;
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer hit {target?.SafeName} after {b.Distance:F1} m: "
            + $"x{multiplier:F2}{charged}, effectiveness {hit.Effectiveness:F2}, {hit.HealthDamage:F2} damage before armour "
            + $"(base {hit.BaseHealthDamage:F2}, {hit.ImpactType}, DamageX {ImpactHit.DamageMultiplier:F2}, health x{hit.HealthMultiplier:F2}).");
        // Knocked back the way it was going (before the hit turned it), as far as its weight carries.
        if (target != null) Knockback.Push(b, target, b.LastVelocity, Knockback.Meters(b));
        // A thrown hit stuns, whatever the hammer weighs.
        Stun.Hit(target, Config.StunSeconds);
        if (target != null) Flight.Struck(b, target);
        // Practising: a throw that finds its mark completes the practice.
        if (b.Trial && b.Thrower != null) Practice.Thrown(b.Thrower, b.Def);
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        Storm.Strike(b, hit.Point, health);
        if (b.Overcharged) Blast.Charged(b, hit.Point, health, target);
        return true;
    }

    // The level-up burst, as feedback that the binding took.
    public static void Celebrate(Player player) => Core.Guard("bind effect", () =>
    {
        if (player.ProgressionManager != null) LevelUpEffect(player.ProgressionManager, false);
    });

    // What the thrower had charged as they let go: the strongest Power Strike or Power Hit, and its multiplier.
    public static PickupBasedSkill Charged(Player player, Pickup pickup, out float multiplier)
    {
        multiplier = 1f;
        var helper = player.GetComponent<PlayerToolBasedSkillHelper>();
        if (helper == null || !helper.HeldInteractables.TryGetValue(pickup, out var handler)) return null;
        PickupBasedSkill best = null;
        foreach (var pair in handler.SkillsToInputs)
        {
            if (!pair.Value.IsActive || pair.Key.Skill is not PickupBasedSkill skill) continue;
            float m = skill switch
            {
                PowerStrike ps => StrikeMultiplier(ps),
                PowerHit ph => Level(HitMultipliers(ph), player.ProgressionManager.GetLevel(ph)),
                _ => 1f,
            };
            if (m > multiplier)
            {
                multiplier = m;
                best = skill;
            }
        }
        return best;
    }

    private static float Level(float[] perLevel, int level)
    {
        if (perLevel == null || perLevel.Length == 0) return 1f;
        return perLevel[Mathf.Clamp(level - 1, 0, perLevel.Length - 1)];
    }
}
