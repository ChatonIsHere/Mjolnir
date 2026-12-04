using System;
using System.Collections.Generic;
using System.Linq;
using Alta.Networking;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(Runeforged.ClientMod), "Runeforged", Runeforged.Core.Version, "ChatonIsHere", "https://github.com/ChatonIsHere/Runeforged")]
[assembly: MelonGame("Alta", "A Township Tale")]
[assembly: MelonAdditionalDependencies("CustomSkillsAPI", "Runeworks.Client")]
[assembly: MelonOptionalDependencies("TabletUILib", "Grippy")]

namespace Runeforged;

// The client build. It shows the skill in the tree and the server's flight as the server flies it, and the admin app
// when the server says so. It decides nothing; it tells the server only which hands hold something, and an admin's
// tablet presses, and (with Grippy) which drops are only a slid grip.
public class ClientMod : MelonMod
{
    private static bool IsServer { get; } =
        Environment.GetCommandLineArgs().Any(a => string.Equals(a, "/start_server", StringComparison.OrdinalIgnoreCase));

    public override void OnInitializeMelon()
    {
        Core.Init(LoggerInstance, HarmonyInstance);
        if (IsServer)
        {
            LoggerInstance.Warning("This is Runeforged's client build, on a server: it does nothing here. Install Runeforged.Server.");
            return;
        }
        Skills.Register();
        Mixer.Init();
        Settings.Init();
        _tablet = RegisteredMelons.Any(m => m.Info.Name == "TabletUILib");
        if (_tablet) TabletRegister();
        Wire.Start();
        Wire.Received += Received;
        Core.Patch(AccessTools.Method(typeof(NetworkRigidbody), nameof(NetworkRigidbody.LerpAuthorityFromClient)), "Flight",
            typeof(FlightView), prefix: nameof(FlightView.Lerp));
        Carry.Patch();
        ArrowView.Patch();
        LoggerInstance.Msg($"Runeforged {Core.Version} (client).");
    }

    // Every mod has loaded by now, so Grippy can be found if it's there.
    public override void OnLateInitializeMelon()
    {
        if (!IsServer) GrippyLink.Start();
    }

    private static bool _seenFlight, _seenPull, _tablet, _admin;
    // Each charged hammer's charge (0-1).
    private static readonly Dictionary<uint, float> Overcharged = new();
    private static readonly List<uint> Scratch = new();

    // Arcs crackle on a hammer while it flies or while it's charged, more of them the more charge.
    private static void Sparks(uint entity)
    {
        Overcharged.TryGetValue(entity, out float charge);
        // Only a Thor charge crackles; plain flight doesn't.
        if (charge <= 0f) Lightning.Stop(entity);
        else if (Heads.Of(entity) is { } head) Lightning.Crackle(entity, head, charge);
    }

    // Charged hammers that have gone (unloaded, destroyed) are forgotten. Bolts onto a hammer come only from the server,
    // while it's being charged (WireKind.Bound).
    private static float _nextPrune;

    private static void Prune()
    {
        if (Overcharged.Count == 0 || Time.time < _nextPrune) return;
        _nextPrune = Time.time + 1f;
        Scratch.Clear();
        Scratch.AddRange(Overcharged.Keys);
        foreach (var entity in Scratch)
            if (Heads.Of(entity) == null) Overcharged.Remove(entity);
    }

    private static void Received(WireMessage m)
    {
        // Once each, so a log shows the server's messages get through.
        if ((WireKind)m.Kind == WireKind.Flight && !_seenFlight) Core.Log.Msg($"First flight message from the server ({m.Entity}).");
        if ((WireKind)m.Kind == WireKind.Pull && !_seenPull) Core.Log.Msg($"First pull message from the server ({m.Entity}).");
        _seenFlight |= (WireKind)m.Kind == WireKind.Flight;
        _seenPull |= (WireKind)m.Kind == WireKind.Pull;
        switch ((WireKind)m.Kind)
        {
            case WireKind.Flight:
                bool was = FlightView.IsFlying(m.Entity);
                FlightView.Set(m.Entity, m.On);
                if (m.On && !was) MagicView.Flare(m.Entity, Futhark.Raidho);
                Sparks(m.Entity);
                if (m.On && !was && Heads.Of(m.Entity) is { } off) Sounds.At(SoundEffect.ArrowWoosh, off.position, off.gameObject);
                break;
            case WireKind.Pull: PullView.Set(m.Entity, m.On); break;
            case WireKind.Hofund: HofundAim.Set(m.On); break;
            case WireKind.Sight: SightView.Set(m.Text); break;
            case WireKind.Arrow: ArrowView.Set(m.Entity, m.On, m.Text); break;
            case WireKind.Knockback: KnockView.Set(m.Text, m.Millis); break;
            case WireKind.State: BoundView.Set(m.Entity, m.On, m.Level, m.Millis); break;
            case WireKind.Magic: MagicView.Set(m.Entity, m.On, m.Text); break;
            case WireKind.Flare: MagicView.Flare(m.Entity, (int)m.Level); break;
            case WireKind.Stream: StreamView.Set(m.Entity, m.On, m.Text); break;
            case WireKind.Chain:
                ChainView.Set(m.Entity, m.Text);
                MagicView.Flare(m.Entity, Futhark.Hagalaz);
                break;
            case WireKind.StormStrike: ChainView.Storm(m.Text); break;
            case WireKind.Share: ChainView.Share(m.Entity, m.Text); break;
            case WireKind.SpinShow:
                SpinView.Heard(m.Entity, m.On ? m.Level / 100f : 0f, m.Text);
                break;
            case WireKind.Called:
                if (m.On && m.Level == 3) CallFeel.Perfect(m.Entity);
                else if (m.On) CallFeel.Begin(m.Entity, m.Level == 1);
                else CallFeel.End(m.Entity);
                break;
            case WireKind.Fly:
                if (m.On) FlyView.Begin(m.Entity, m.Text);
                else FlyView.Stop();
                break;
            case WireKind.Lift:
                if (float.TryParse(m.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float height))
                    Lift.Begin(m.On, m.Millis / 1000f, height);
                break;
            case WireKind.Bound:
                // The bind and Thor sounds started before this and carry the thunder.
                if (Heads.Of(m.Entity) is { } bound) Lightning.Strike(bound.position);
                break;
            case WireKind.Sound:
                if (m.On) Mixer.Play((SoundId)m.Level, m.Entity, m.Millis / 1000f);
                else Mixer.Stop((SoundId)m.Level, m.Entity);
                break;
            case WireKind.Slam:
                if (Heads.Of(m.Entity) is { } slam)
                {
                    if (m.Level == 2) Lightning.Shock(slam.position);
                    Sounds.At(m.Level == 2 ? SoundEffect.TurabadaGroundSlamLarge : SoundEffect.TurabadaHeavySteps, slam.position, slam.gameObject);
                }
                break;
            case WireKind.Shock:
                if (Heads.Of(m.Entity) is { } hit)
                {
                    Lightning.Shock(hit.position);
                    Sounds.At(SoundEffect.StingerCast, hit.position, hit.gameObject);
                }
                break;
            case WireKind.Overcharged:
                bool charged = Overcharged.ContainsKey(m.Entity);
                if (m.On && m.Level > 0) Overcharged[m.Entity] = Mathf.Clamp01(m.Level / 100f);
                else Overcharged.Remove(m.Entity);
                BoundView.Charge(m.Entity, m.On ? Mathf.Clamp01(m.Level / 100f) : 0f);
                MagicView.Charge(m.Entity, m.On ? Mathf.Clamp01(m.Level / 100f) : 0f);
                // Charging has its own sound; the charge running out uses the game's.
                if (charged && !Overcharged.ContainsKey(m.Entity) && Heads.Of(m.Entity) is { } held)
                    Sounds.At(SoundEffect.HoldUpChargeOff, held.position, held.gameObject);
                Sparks(m.Entity);
                break;
            case WireKind.Admin:
                if (m.On == _admin) break;
                _admin = m.On;
                Core.Log.Msg(m.On ? (_tablet ? "You're a Runeforged admin here: the admin pages are in the Runeforged app on your tablet (Dox Box bubble)." : "You're a Runeforged admin here; install TabletUILib for the admin app.")
                    : "You're not a Runeforged admin here.");
                if (_tablet) TabletAdmin(m.On);
                break;
            case WireKind.Odin:
            case WireKind.List:
            case WireKind.Row:
            case WireKind.Note:
                // A note to a player (a rite's outcome, why not) goes in their log too; admin lines are for the tablet.
                if ((WireKind)m.Kind == WireKind.Note && !_admin && !string.IsNullOrEmpty(m.Text)) Core.Log.Msg(m.Text);
                if (_tablet) TabletMessage(m);
                break;
            case WireKind.Explode:
                if (Heads.Of(m.Entity) is { } blast)
                {
                    // The bolt from the sky only where there's sky; the blast's sparks anywhere.
                    if (Sky.Open(blast.position)) Lightning.Strike(blast.position);
                    Lightning.Shock(blast.position);
                    Sounds.At(SoundEffect.HugeExplosion, blast.position, blast.gameObject);
                }
                break;
        }
    }

    public override void OnUpdate()
    {
        if (IsServer) return;
        FlightView.Tick();
        PullView.Tick();
        KnockView.Tick();
        BoundView.Tick();
        MagicView.Tick();
        FireInput.Tick();
        SpinInput.Tick();
        SpinView.Tick();
        CallFeel.Tick();
        FlyView.Tick();
        Glide.Tick();
        StreamView.Tick();
        ChainView.Tick();
        TasselHint.Tick();
        Settings.Tick();
        Lift.Tick();
        Hands.Tick();
        HofundAim.Tick();
        SightView.Tick();
        Prune();
        Mixer.Tick();
    }

    public override void OnApplicationQuit()
    {
        if (!IsServer) Mixer.Shutdown();
    }

    // Apart, so AdminTablet (and TabletUILib) only load when TabletUILib is installed.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void TabletAdmin(bool on) => Tablet.Admin(on);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void TabletRegister() => Tablet.Register();

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void TabletMessage(WireMessage m)
    {
        switch ((WireKind)m.Kind)
        {
            case WireKind.Odin: Tablet.Odin(m.On); break;
            case WireKind.List: Tablet.List((int)m.Entity); break;
            case WireKind.Row: Tablet.Add(m.Text); break;
            case WireKind.Note:
                if (m.On) Tablet.Event(m.Text);
                else Tablet.Note(m.Text);
                break;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void TabletClear() => Tablet.Clear();

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        _admin = false;
        Mixer.Clear();
        if (_tablet) TabletClear();
        FlightView.Clear();
        PullView.Clear();
        KnockView.Clear();
        BoundView.Clear();
        MagicView.Clear();
        FireInput.Clear();
        SpinInput.Clear();
        SpinView.Clear();
        CallFeel.Clear();
        FlyView.Clear();
        Glide.Clear();
        StreamView.Clear();
        ChainView.Clear();
        TasselHint.Clear();
        Lift.Clear();
        Overcharged.Clear();
        SightView.Clear();
        ArrowView.Clear();
    }
}

// Tells the server when our hands hold something it can't see (the bank, a shrine), so it doesn't read the grip as
// a call or a flick.
internal static class Hands
{
    private static Player _me;
    private static uint _sent = uint.MaxValue;

    public static void Tick()
    {
        var pc = PlayerController.Current;
        var me = pc != null ? pc.NetworkPlayer : null;
        if (me == null) return;
        if (!ReferenceEquals(me, _me))
        {
            _me = me;
            _sent = uint.MaxValue;
        }
        uint busy = (Busy(pc.LeftController) ? 1u : 0u) | (Busy(pc.RightController) ? 2u : 0u);
        if (busy == _sent) return;
        _sent = busy;
        Wire.SendToServer(me, WireKind.HandsBusy, busy, busy != 0);
    }

    private static bool Busy(Controller c) => c != null && c.Interactor != null && c.Interactor.IsInteracting;
}

// A hammer the server is flying: no gravity here either, and follow the server at once instead of the usual second
// of trusting our own physics after a throw.
internal static class FlightView
{
    private static readonly HashSet<uint> Flying = new();

    public static void Set(uint entity, bool on)
    {
        if (on) Flying.Add(entity);
        else Flying.Remove(entity);
        var e = NetworkSceneManager.Current?.GetEntity(entity);
        var body = e?.CommonPickup?.Rigidbody;
        if (body != null) body.useGravity = !on;
        if (on) e?.CommonPickup?.NetworkRigidbody?.LerpAuthorityFromClient(0.3f, 1f);
    }

    // Prefix on NetworkRigidbody.LerpAuthorityFromClient: no window of ignoring the server for a flying hammer, nor for
    // any bound one let go of (the server weights its head as it falls, and it may come to rest on a creature, which
    // dropped things fall through here), nor for a spear (the server turns it point first and helps its aim).
    public static void Lerp(NetworkRigidbody __instance, ref float initialLerp)
    {
        if (__instance.Entity is { } e && (Flying.Contains(e.Identifier) || BoundView.IsBound(e.Identifier)
            || Recipes.Match(e.CommonPickup) is { Head.Kind: HeadKind.Spear })) initialLerp = 0.3f;
    }

    // A hammer that spawns here mid-flight, or whose gravity something else turned back on.
    public static void Tick()
    {
        if (Flying.Count == 0) return;
        var scene = NetworkSceneManager.Current;
        if (scene == null) return;
        foreach (var id in Flying)
        {
            var body = scene.GetEntity(id)?.CommonPickup?.Rigidbody;
            if (body != null && body.useGravity) body.useGravity = false;
        }
    }

    public static bool IsFlying(uint entity) => Flying.Contains(entity);

    public static void Clear() => Flying.Clear();
}

// Knocked back by a heavy hammer (PvP): our body slides that far, the server having checked it's clear, easing out.
internal static class KnockView
{
    private static Vector3 _move;
    private static float _start, _end, _done;

    public static void Set(string text, uint millis)
    {
        var p = (text ?? "").Split(',');
        if (p.Length != 3) return;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (!float.TryParse(p[0], System.Globalization.NumberStyles.Float, ci, out float x)
            || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, ci, out float y)
            || !float.TryParse(p[2], System.Globalization.NumberStyles.Float, ci, out float z)) return;
        _move = Vector3.ClampMagnitude(new Vector3(x, y, z), 6f);
        _start = Time.time;
        _end = _start + Mathf.Max(0.05f, millis / 1000f);
        _done = 0f;
    }

    public static void Tick()
    {
        if (_done >= 1f || _end <= 0f) return;
        var pc = PlayerController.Current;
        if (pc == null)
        {
            _done = 1f;
            return;
        }
        float k = Mathf.Clamp01((Time.time - _start) / (_end - _start));
        float eased = 1f - (1f - k) * (1f - k);
        var step = _move * (eased - _done);
        _done = k >= 1f ? 1f : eased;
        if (step.sqrMagnitude < 1e-8f) return;
        pc.LocomotionController.MoveTo(pc.PlayerFeetPosition + step, LocomotionFunction.ForcedLocomotion);
        pc.MarkMovedForViewComfort();
    }

    public static void Clear() => _done = 1f;
}

// Holding a hammer its owner called back: our body follows it, keeping the hand where it was on the handle.
internal static class PullView
{
    private const float MaxStep = 0.5f;
    private static uint _entity;
    private static Vector3 _offset;
    private static bool _on;

    public static void Set(uint entity, bool on)
    {
        Clear();
        if (!on) return;
        var hand = HandOn(entity, out var hammer);
        if (hand == null) return;
        _entity = entity;
        _offset = HandPosition(hand) - hammer.transform.position;
        _on = true;
        Carry.Begin(PlayerController.Current);
    }

    public static void Tick()
    {
        if (!_on) return;
        var hand = HandOn(_entity, out var hammer);
        var pc = PlayerController.Current;
        if (hand == null || pc == null)
        {
            Clear();
            return;
        }
        var step = hammer.transform.position + _offset - HandPosition(hand);
        if (step.sqrMagnitude < 0.0001f) return;
        if (step.sqrMagnitude > MaxStep * MaxStep) step *= MaxStep / step.magnitude;
        // Carried, so it can lift us too and a drop on the way isn't a fall.
        Carry.Move(pc, pc.PlayerFeetPosition + step);
    }

    public static void Clear()
    {
        if (!_on) return;
        _on = false;
        Carry.End();
    }

    // Our hand holding that entity, if one is.
    private static Controller HandOn(uint entity, out Pickup hammer)
    {
        hammer = null;
        var pc = PlayerController.Current;
        if (pc == null) return null;
        foreach (var c in new[] { pc.RightController, pc.LeftController })
        {
            if (c?.Interactor?.InteractingWith is Pickup p && p.CraftingPart?.GetTopLevel()?.Pickup is { } top
                && top.Entity != null && top.Entity.Identifier == entity)
            {
                hammer = top;
                return c;
            }
        }
        return null;
    }

    private static Vector3 HandPosition(Controller c) => c.GripPoint != null ? c.GripPoint.position : c.transform.position;
}

// Grippy (optional, client only) re-reports a slid grip as a drop and a grab of the same item. The server hears it
// from us first, so it doesn't take that drop for a throw. Our own hands never let go, so HandsBusy needs nothing.
internal static class GrippyLink
{
    public static void Start()
    {
        var regrabbing = AccessTools.TypeByName("Grippy.GrippyApi")?.GetEvent("Regrabbing");
        if (regrabbing == null) return;
        regrabbing.AddEventHandler(null, (Action<Pickup, Interactor>)Regrabbing);
        Core.Log.Msg("Grippy is here: sliding a grip on a hammer isn't a throw.");
    }

    private static void Regrabbing(Pickup pickup, Interactor hand)
    {
        var pc = PlayerController.Current;
        var me = pc != null ? pc.NetworkPlayer : null;
        if (me == null || pickup?.Entity == null) return;
        Wire.SendToServer(me, WireKind.Regrab, pickup.Entity.Identifier, true);
    }
}
