using System;
using System.Collections.Generic;
using Alta.Impact;
using Alta.Networking.Scripts.Player;
using HarmonyLib;
using UnityEngine;

namespace Mjolnir;

// What the server does with hits: Power Strikes on an anvil bind a hammer, and a flying bound hammer hits harder.
internal static class Hits
{
    private static readonly HashSet<uint> Anvils = new() { 23182, 24218 };

    private static readonly AccessTools.FieldRef<ImpactDetector, Dictionary<ImpactTool, float>> Cooldowns =
        AccessTools.FieldRefAccess<ImpactDetector, Dictionary<ImpactTool, float>>("hitCooldowns");
    private static readonly AccessTools.FieldRef<PowerStrike, float> StrikeMultiplier =
        AccessTools.FieldRefAccess<PowerStrike, float>("damageMultiplier");
    private static readonly AccessTools.FieldRef<PowerHit, float[]> HitMultipliers =
        AccessTools.FieldRefAccess<PowerHit, float[]>("damageModifierPerLevel");
    private static readonly Action<PlayerProgressionManager, bool> LevelUpEffect =
        AccessTools.MethodDelegate<Action<PlayerProgressionManager, bool>>(
            AccessTools.Method(typeof(PlayerProgressionManager), "OnLeveledUp"));

    private sealed class Progress
    {
        public uint Hammer;
        public int Strikes;
        public float First;
    }

    private static readonly Dictionary<int, Progress> Binding = new();

    // Set while an anvil hit runs through the player's Forging Power Strike, to see if it fires.
    private static Player _anvilPlayer;
    private static Pickup _anvilHammer;

    public static int Pending => Binding.Count;

    public static void Start() => ProfessionSkill.OnSkillExecuted += Executed;

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) Binding.Remove(player.UserInfo.Identifier);
    }

    // Prefix on ImpactDetector.OnToolHit, before the cooldown and the damage. False swallows the hit.
    public static bool ToolHit(ImpactDetector __instance, ImpactHitWithTool impactWithTool)
    {
        try
        {
            var tool = impactWithTool?.Tool;
            if (tool == null || !tool.HasPickup || tool.Pickup == null) return true;
            if (Cooldowns(__instance).TryGetValue(tool, out float until) && Time.realtimeSinceStartup < until) return true;
            var pickup = tool.Pickup;
            var entity = ((Alta.Networking.INetworkEntityBehaviour)__instance).Entity;
            if (entity?.PrefabRoot?.Prefab != null && Anvils.Contains(entity.PrefabRoot.Prefab.Hash))
            {
                AnvilHit(impactWithTool, pickup);
                return true;
            }
            var b = Hammers.Of(pickup);
            if (b == null || !b.Flying || pickup.IsInteractedWith) return true;
            return FlyingHit(b, __instance, impactWithTool);
        }
        catch (Exception e)
        {
            Core.Log.Error($"tool hit: {e}");
            return true;
        }
    }

    // A thrown or called hammer hitting something alive.
    private static bool FlyingHit(Bound b, ImpactDetector detector, ImpactHitWithTool hit)
    {
        var health = detector.HealthTarget;
        if (health == null) return true;
        if (health is PlayerHealth ph && ph.Player?.NetworkPlayer?.UserInfo?.Identifier == b.Owner) return false;
        // Once per throw: a creature it has already hit (or given up on) only gets bumped, not hit again.
        var struck = health.Entity?.PrefabRoot ?? health.Entity;
        if (struck != null && b.Targeted.Contains(struck.Identifier)) return false;
        var f = b.Recipe.Flight;
        if (hit.Effectiveness < f.EffectivenessFloor) hit.Effectiveness = f.EffectivenessFloor;
        float multiplier = Flight.DistanceMultiplier(b);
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
        if (target != null) Flight.Struck(b, target.Identifier);
        return true;
    }

    // An anvil hit with a valid hammer counts toward the player's Forging Power Strike, as hot metal would.
    private static void AnvilHit(ImpactHitWithTool hit, Pickup pickup)
    {
        var player = hit.HittingPlayer;
        if (player?.UserInfo == null || !Weight.HeldByAny(pickup, player.UserInfo.Identifier)) return;
        if (Recipes.Match(pickup) == null || !Skill.Owns(player)) return;
        var helper = player.GetComponent<PlayerToolBasedSkillHelper>();
        if (helper == null || !helper.HeldInteractables.TryGetValue(pickup, out var handler)) return;
        _anvilPlayer = player;
        _anvilHammer = pickup;
        try
        {
            handler.ReceiveHit(ProgressionPath.Forging, hit);
        }
        finally
        {
            _anvilPlayer = null;
            _anvilHammer = null;
        }
    }

    private static void Executed(IPlayer who, ProfessionSkill skill) => Core.Guard("skill executed", () =>
    {
        if (_anvilPlayer == null || skill is not PowerStrike strike || strike.Path != ProgressionPath.Forging) return;
        if (who is not Player player || player != _anvilPlayer) return;
        Struck(player, _anvilHammer);
    });

    // One Power Strike on the anvil. Enough of them in time binds the hammer.
    private static void Struck(Player player, Pickup pickup)
    {
        int id = player.UserInfo.Identifier;
        float now = Time.time;
        uint hammer = pickup.Entity.Identifier;
        if (!Binding.TryGetValue(id, out var p) || p.Hammer != hammer || now - p.First > Config.BindWindowSeconds)
        {
            p = new Progress { Hammer = hammer, First = now };
            Binding[id] = p;
        }
        p.Strikes++;
        if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} Power Struck the anvil ({p.Strikes}/{Config.BindStrikes}).");
        if (p.Strikes < Config.BindStrikes) return;
        Binding.Remove(id);
        if (Hammers.Of(pickup) is { } already && already.Owner == id && !already.Trial) return;
        Hammers.Bind(id, player.UserInfo.Username, pickup, Recipes.Match(pickup), trial: false);
        Celebrate(player);
        Core.Log.Msg($"{player.UserInfo.Username} bound a hammer.");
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
