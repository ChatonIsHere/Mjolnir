using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// Stormcaller (hammers) and Storm Edge (axes): an attuned weapon raised straight up over its owner's head and held
// there for StormcallerRaiseSeconds calls the storm, and lightning comes down onto it, charging it more the longer it's
// held up. A charged weapon is empowered (a wider homing cone, more range, a higher damage cap). Also: practising one
// of the mod's orbs counts at once.
internal static class Stormcall
{
    private const float CheckInterval = 0.1f;
    // While a weapon is held up charging, a bolt comes down onto it every this many seconds (at random between).
    private const float ChargeBoltMin = 1f, ChargeBoltMax = 2f;

    // Players whose practice at one of the mod's orbs has been counted, until they stop practising.
    private static readonly HashSet<int> Practised = new();
    private static float _next;

    public static int Count => Practised.Count;

    // Practising at one of the mod's orbs counts at once: the practice area's Training Hammer can't be thrown well
    // enough to test anything, so there's nothing to pass.
    private static void Practise(Player player, int id)
    {
        var orb = player.ProgressionManager?.PracticingOrb;
        if (Skills.Of(orb?.Skill) is not { } skill)
        {
            Practised.Remove(id);
            return;
        }
        if (!Practised.Add(id)) return;
        skill.Instance.Executed(player);
        Core.Log.Msg($"{player.UserInfo.Username} practised {skill.Name} ({skill.Tree}): counted at once.");
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) Practised.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _next) return;
        _next = now + CheckInterval;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            var pc = player.PlayerController;
            if (pc == null || !pc.IsAlive) continue;
            Practise(player, player.UserInfo.Identifier);
            Check(player, pc, pc.RightController, now);
            Check(player, pc, pc.LeftController, now);
        }
    }

    private static void Check(Player player, PlayerController pc, Controller hand, float now)
    {
        if (Hammers.Of(Hands.Top(hand)) is { Trial: false } b && Odin.Wields(b, player)) Charge(b, player, pc, hand, now);
    }

    private static void Charge(Bound b, Player player, PlayerController pc, Controller hand, float now)
    {
        // Held in both hands, it's seen twice a look.
        if (b.ChargeTick == now) return;
        b.ChargeTick = now;
        if (hand.transform.position.y < pc.Head.position.y + Config.BindAboveHead)
        {
            // Lowered before the first bolt: nothing comes, and the sound stops.
            if (b.StrikeAt > 0f) Wire.Sound(SoundId.Charge, b.Entity.Identifier, false);
            b.StrikeAt = 0f;
            b.RaisedSince = -1f;
            b.Charging = false;
            return;
        }
        // Lightning comes from the sky: under a roof nothing starts, and a charge already building holds where it is.
        bool sky = Sky.Open(b.Pickup.transform.position);
        if (!b.Charging)
        {
            if (b.StrikeAt == 0f)
            {
                if (!sky || !(Skills.Has(player, Skills.Charger(b.Def)) || Odin.IsOn(player)))
                {
                    b.RaisedSince = -1f;
                    return;
                }
                // Held up long enough: the charge sound starts, and the first bolt comes with it.
                if (b.RaisedSince < 0f) b.RaisedSince = now;
                if (now - b.RaisedSince < Config.RaiseSeconds) return;
                b.RaisedSince = -1f;
                b.StrikeAt = now + Config.ChargeStrikeSeconds;
                Wire.Sound(SoundId.Charge, b.Entity.Identifier, true);
                return;
            }
            if (now < b.StrikeAt) return;
            b.StrikeAt = 0f;
            if (!sky)
            {
                Wire.Sound(SoundId.Charge, b.Entity.Identifier, false);
                return;
            }
            b.Charging = true;
            b.NextChargeBolt = now + Random.Range(ChargeBoltMin, ChargeBoltMax);
            b.Overcharge = Mathf.Max(b.Overcharge, Config.OverchargeStart);
            Wire.SendToAll(WireKind.Bound, b.Entity.Identifier, true);
            if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} called lightning down onto {b.OwnerName}'s {b.Def.Name.ToLowerInvariant()}.");
        }
        // Streaming spends the charge: it doesn't build while the stream runs, or it would never run out.
        else if (sky && !b.Firing)
        {
            b.Overcharge = Mathf.Min(1f, b.Overcharge + CheckInterval * b.ChargeRate * Storm.Boost / Mathf.Max(0.1f, Config.OverchargeBuildSeconds));
            // Bolts keep coming down onto it while it's held up charging, and only then.
            if (now >= b.NextChargeBolt)
            {
                b.NextChargeBolt = now + Random.Range(ChargeBoltMin, ChargeBoltMax);
                Wire.SendToAll(WireKind.Bound, b.Entity.Identifier, true);
            }
        }
        b.OverchargedUntil = now + Config.OverchargeSeconds;
        SendCharge(b);
    }

    // The console's way in, for tests.
    public static void SetOvercharge(Bound b, float level)
    {
        b.Overcharge = Mathf.Clamp01(level);
        b.OverchargedUntil = Time.time + Config.OverchargeSeconds;
        SendCharge(b);
    }

    // Clients draw the charge in tenths, so a new tenth is worth telling them.
    public static void SendCharge(Bound b)
    {
        int level = Mathf.CeilToInt(b.Overcharge * 10f) * 10;
        if (level == b.SentLevel || b.Entity == null) return;
        b.SentLevel = level;
        Wire.SendToAll(WireKind.Overcharged, b.Entity.Identifier, level > 0, level: (uint)level);
    }

    public static void EndOvercharge(Bound b)
    {
        b.Charging = false;
        if (!b.Overcharged) return;
        b.Overcharge = 0f;
        SendCharge(b);
    }

    // Each physics step for a bound weapon: put away in a slot it lets its charge go, and a charge left too long fades
    // (not mid-throw).
    public static void TickHammer(Bound b)
    {
        if (b.Pickup.IsDocked && b.Overcharged) EndOvercharge(b);
        if (b.Overcharged && !b.Charging && !b.Flying && Time.time >= b.OverchargedUntil) EndOvercharge(b);
    }
}
