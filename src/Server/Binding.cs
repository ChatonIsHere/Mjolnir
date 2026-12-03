using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// Heartcall on a valid hammer, then raising it overhead, binds it (with Worthy). On your own hammer, Heartcall
// empowers it, and with Thor the same raise calls lightning down onto it, building while held up.
internal static class Binding
{
    private const float CheckInterval = 0.1f;
    // While a hammer is held up charging, a bolt comes down onto it every this many seconds (at random between).
    private const float ChargeBoltMin = 1f, ChargeBoltMax = 2f;

    // Players whose practice at a Mjolnir orb has been counted, until they stop practising.
    private static readonly HashSet<int> Practised = new();

    // Practising at a Mjolnir orb (Worthy, Thor or Stormrider) counts at once: the practice area's Training Hammer can't
    // be thrown well enough to test anything, so there's nothing to pass.
    private static void Practise(Player player, int id)
    {
        var orb = player.ProgressionManager?.PracticingOrb;
        if (orb == null || Skill.Instance == null || orb.Skill != Skill.Instance)
        {
            Practised.Remove(id);
            return;
        }
        if (!Practised.Add(id)) return;
        Skill.Instance.Executed(player);
        Core.Log.Msg($"{player.UserInfo.Username} practised {orb.Slot?.Name ?? Skill.Name}: counted at once.");
    }

    private sealed class State
    {
        public Pickup Hammer;
        // When Heartcall was first seen charged on this hammer; 0 when it isn't.
        public float ChargedAt;
        // Raised under a roof: said once a try.
        public bool ToldNoSky;
        // Raised in time: the bind sound is playing, and the hammer (this entity) is bound at BindAt.
        public float BindAt;
        public uint BindEntity;
    }

    private static readonly Dictionary<int, State> States = new();
    private static float _next;

    public static int Count => States.Count;

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) Practised.Remove(player.UserInfo.Identifier);
        if (player?.UserInfo != null) States.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _next) return;
        _next = now + CheckInterval;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            var pc = player.PlayerController;
            if (pc == null || !pc.IsAlive)
            {
                States.Remove(id);
                continue;
            }
            Practise(player, id);
            if (!Skill.Owns(player))
            {
                States.Remove(id);
                continue;
            }
            Check(player, id, pc, pc.RightController, now);
            Check(player, id, pc, pc.LeftController, now);
            // Let go before the bolt: no binding, and the sound stops.
            if (States.TryGetValue(id, out var st) && st.BindAt > 0f && now > st.BindAt + 0.5f) CancelBind(player, st);
        }
    }

    private static void Check(Player player, int id, PlayerController pc, Controller hand, float now)
    {
        if (hand?.Interactor?.InteractingWith is not Pickup held) return;
        var hammer = held.CraftingPart?.GetTopLevel()?.Pickup ?? held;
        if (Recipes.Match(hammer) == null) return;
        var input = HeartcallInput(player, hammer, out var heartcall);
        if (Hammers.Of(hammer) is { Trial: false } bound)
        {
            // Someone else's hammer can't be bound out from under them.
            if (Odin.Wields(bound, player)) Charge(bound, player, pc, hand, heartcall, input, now);
            return;
        }
        if (!States.TryGetValue(id, out var s))
        {
            if (input == null || !input.IsActive) return;
            States[id] = s = new State();
        }
        if (s.Hammer != hammer)
        {
            if (s.BindAt > 0f) CancelBind(player, s);
            s.Hammer = hammer;
            s.ChargedAt = 0f;
        }
        if (s.BindAt > 0f)
        {
            if (now >= s.BindAt) Bind(player, id, s, Hands.Of(pc, hand) ?? Hand.Right, hammer, input);
            return;
        }
        if (input == null || !input.IsActive)
        {
            s.ChargedAt = 0f;
            s.ToldNoSky = false;
            return;
        }
        if (s.ChargedAt == 0f)
        {
            s.ChargedAt = now;
            if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} charged Heartcall; raise the hammer within {Config.BindRaiseSeconds:F0} s.");
        }
        if (now - s.ChargedAt > Config.BindRaiseSeconds) return;
        if (hand.transform.position.y < pc.Head.position.y + Config.BindAboveHead) return;
        // The lightning that binds it comes from the sky, so it has to see the sky.
        if (!Sky.Open(hammer.transform.position))
        {
            if (Config.Debug && !s.ToldNoSky) Core.Log.Msg($"{player.UserInfo.Username} raised a hammer under a roof: no lightning, no binding.");
            s.ToldNoSky = true;
            return;
        }

        // Raised to the sky in time: the bind sound starts, and the bolt and the binding come with its thunder.
        s.BindAt = now + Config.BindStrikeSeconds;
        s.BindEntity = hammer.Entity.Identifier;
        Wire.Sound(SoundId.Bind, s.BindEntity, true);
        if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} raised a hammer to the sky; the bolt comes in {Config.BindStrikeSeconds:F2} s.");
    }

    private static void CancelBind(Player player, State s)
    {
        Wire.Sound(SoundId.Bind, s.BindEntity, false);
        s.BindAt = 0f;
        s.ChargedAt = 0f;
        if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} let go before the bolt: no binding.");
    }

    // The bolt: bound. The Heartcall charge is spent on it.
    private static void Bind(Player player, int id, State s, Hand hand, Pickup hammer, ISkillInputMethod input)
    {
        input?.Reset(isCallingEvent: true);
        States.Remove(id);
        var b = Hammers.Bind(id, player.UserInfo.Username, hand, hammer, Recipes.Match(hammer), trial: false);
        Hits.Celebrate(player);
        Wire.SendToAll(WireKind.Bound, b.Entity.Identifier, true);
        Core.Log.Msg($"{player.UserInfo.Username} bound a hammer to their {Hands.Name(hand)} hand.");
    }

    // Heartcall on a bound hammer you wield. The moment it charges, the hammer is empowered (Heartcall itself carries
    // on as normal, forging bonus and all). With Thor, raising it above your head soon after, the binding gesture,
    // brings lightning down onto it (no level-up this time), and it builds the longer it's held up.
    private static void Charge(Bound b, Player player, PlayerController pc, Controller hand, PickupBasedSkill heartcall,
        ISkillInputMethod input, float now)
    {
        // Held in both hands, it's seen twice a look.
        if (b.ChargeTick == now) return;
        b.ChargeTick = now;
        bool active = input != null && input.IsActive;
        if (active && !b.HeartcallWasActive)
        {
            Empower(b, player, heartcall);
            b.RaiseUntil = now + Config.BindRaiseSeconds;
        }
        b.HeartcallWasActive = active;

        if (hand.transform.position.y < pc.Head.position.y + Config.BindAboveHead)
        {
            // Lowered before the first bolt: nothing comes, and the sound stops.
            if (b.StrikeAt > 0f) Wire.Sound(SoundId.Charge, b.Entity.Identifier, false);
            b.StrikeAt = 0f;
            b.Charging = false;
            return;
        }
        // Lightning comes from the sky: under a roof nothing starts, and a charge already building holds where it is.
        bool sky = Sky.Open(b.Pickup.transform.position);
        if (!b.Charging)
        {
            if (b.StrikeAt == 0f)
            {
                // Raised in time: the charge sound starts, and the first bolt comes with it.
                if (now > b.RaiseUntil || !(Skill.Level(player) >= 2 || Odin.IsOn(player)) || !sky) return;
                b.RaiseUntil = 0f;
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
            if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} called lightning down onto {b.OwnerName}'s hammer.");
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

    // Empowered for a while. Heartcall's glow is put on the hammer itself, so it stays on in flight (the game drops
    // it when the hammer leaves the hand); Throws puts it back after a release.
    private static void Empower(Bound b, Player player, PickupBasedSkill heartcall)
    {
        Disempower(b);
        b.EmpowerSkill = heartcall;
        b.EmpowerPlayer = player;
        b.EmpoweredUntil = Time.time + Config.EmpowerSeconds;
        heartcall.SetEffectActive(b.Pickup, player, isEffectActive: true);
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} empowered their hammer for {Config.EmpowerSeconds:F0} s.");
    }

    // Ends an empowerment: on time, or when the binding ends.
    public static void Disempower(Bound b)
    {
        if (b.EmpowerSkill == null) return;
        var skill = b.EmpowerSkill;
        var player = b.EmpowerPlayer;
        b.EmpowerSkill = null;
        b.EmpowerPlayer = null;
        b.EmpoweredUntil = 0f;
        if (player != null && b.Pickup != null)
            Core.Guard("end empower", () => skill.SetEffectActive(b.Pickup, player, isEffectActive: false));
    }

    public static void EndOvercharge(Bound b)
    {
        b.Charging = false;
        if (!b.Overcharged) return;
        b.Overcharge = 0f;
        SendCharge(b);
    }

    // After its owner lets go: Heartcall's glow back on an empowered hammer.
    public static void Released(Bound b)
    {
        if (b.EmpowerSkill != null && b.EmpowerPlayer != null && b.Empowered)
            Core.Guard("empower glow", () => b.EmpowerSkill.SetEffectActive(b.Pickup, b.EmpowerPlayer, isEffectActive: true));
    }

    // Each physics step for a bound hammer: an empowerment ends on time, and a charge left too long fades (not mid-throw).
    public static void TickHammer(Bound b)
    {
        float now = Time.time;
        if (b.EmpowerSkill != null && now >= b.EmpoweredUntil) Disempower(b);
        // Put away in a slot, it lets its charge and glow go.
        if (b.Pickup.IsDocked)
        {
            if (b.EmpowerSkill != null) Disempower(b);
            if (b.Overcharged) EndOvercharge(b);
        }
        if (b.Overcharged && !b.Charging && !b.Flying && now >= b.OverchargedUntil) EndOvercharge(b);
    }

    // The player's Heartcall input on that hammer, if they have Heartcall.
    private static ISkillInputMethod HeartcallInput(Player player, Pickup hammer, out PickupBasedSkill heartcall)
    {
        heartcall = null;
        var helper = player.GetComponent<PlayerToolBasedSkillHelper>();
        if (helper == null || !helper.HeldInteractables.TryGetValue(hammer, out var handler)) return null;
        foreach (var pair in handler.SkillsToInputs)
            if (pair.Key.Skill is HeartCall h)
            {
                heartcall = h;
                return pair.Value;
            }
        return null;
    }
}
