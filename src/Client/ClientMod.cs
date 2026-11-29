using System;
using System.Collections.Generic;
using System.Linq;
using Alta.Networking;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(Mjolnir.ClientMod), "Mjolnir", Mjolnir.Core.Version, "ChatonIsHere", "https://github.com/ChatonIsHere/Mjolnir")]
[assembly: MelonGame("Alta", "A Township Tale")]
[assembly: MelonAdditionalDependencies("CustomSkillsAPI")]
[assembly: MelonOptionalDependencies("TabletUILib")]

namespace Mjolnir;

// The client build. It shows the skill in the tree and the server's flight as the server flies it, and the admin app
// when the server says so. It decides nothing; it tells the server only which hands hold something, and an admin's
// tablet presses.
public class ClientMod : MelonMod
{
    private static bool IsServer { get; } =
        Environment.GetCommandLineArgs().Any(a => string.Equals(a, "/start_server", StringComparison.OrdinalIgnoreCase));

    public override void OnInitializeMelon()
    {
        Core.Init(LoggerInstance, HarmonyInstance);
        if (IsServer)
        {
            LoggerInstance.Warning("This is Mjolnir's client build, on a server: it does nothing here. Install Mjolnir.Server.");
            return;
        }
        Skill.Register();
        Mixer.Init();
        _tablet = RegisteredMelons.Any(m => m.Info.Name == "TabletUILib");
        Wire.Start();
        Wire.Received += Received;
        Core.Patch(AccessTools.Method(typeof(NetworkRigidbody), nameof(NetworkRigidbody.LerpAuthorityFromClient)), "Flight",
            typeof(FlightView), prefix: nameof(FlightView.Lerp));
        LoggerInstance.Msg($"Mjolnir {Core.Version} (client).");
    }

    private static bool _seenFlight, _seenPull, _tablet, _admin;
    // Each charged hammer's charge (0-1), and when it next draws a bolt down.
    private static readonly Dictionary<uint, float> Overcharged = new();
    private static readonly Dictionary<uint, float> NextBolt = new();
    private static readonly List<uint> Scratch = new();

    // Arcs crackle on a hammer while it flies or while it's charged, more of them the more charge.
    private static void Sparks(uint entity)
    {
        Overcharged.TryGetValue(entity, out float charge);
        if (!FlightView.IsFlying(entity) && charge <= 0f) Lightning.Stop(entity);
        else if (Lightning.HeadOf(entity) is { } head) Lightning.Crackle(entity, head, charge);
    }

    // Past half charged, lightning comes down onto the hammer every so often, more often the more charge.
    private static void Bolts()
    {
        if (Overcharged.Count == 0) return;
        float now = Time.time;
        Scratch.Clear();
        Scratch.AddRange(Overcharged.Keys);
        foreach (var entity in Scratch)
        {
            float charge = Overcharged[entity];
            if (charge < 0.5f) continue;
            if (NextBolt.TryGetValue(entity, out float next) && now < next) continue;
            NextBolt[entity] = now + Mathf.Lerp(2.5f, 0.8f, (charge - 0.5f) * 2f) * UnityEngine.Random.Range(0.7f, 1.3f);
            if (Lightning.HeadOf(entity) is { } head)
            {
                // From the sky: none under a roof.
                if (Sky.Open(head.position)) Lightning.Strike(head.position);
            }
            else
            {
                Overcharged.Remove(entity);
                NextBolt.Remove(entity);
            }
        }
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
                Sparks(m.Entity);
                if (m.On && !was && Lightning.HeadOf(m.Entity) is { } off) Sounds.At(SoundEffect.ArrowWoosh, off.position, off.gameObject);
                break;
            case WireKind.Pull: PullView.Set(m.Entity, m.On); break;
            case WireKind.Bound:
                // The bind and Thor sounds started before this and carry the thunder.
                if (Lightning.HeadOf(m.Entity) is { } bound) Lightning.Strike(bound.position);
                break;
            case WireKind.Strike:
                if (Strikes.Parse(m.Text, out var at))
                {
                    Lightning.Strike(at);
                    Mixer.PlayAt(SoundId.Bind, at, m.Millis / 1000f);
                }
                break;
            case WireKind.Sound:
                if (m.On) Mixer.Play((SoundId)m.Level, m.Entity, m.Millis / 1000f);
                else Mixer.Stop((SoundId)m.Level, m.Entity);
                break;
            case WireKind.Shock:
                if (Lightning.HeadOf(m.Entity) is { } hit)
                {
                    Lightning.Shock(hit.position);
                    Sounds.At(SoundEffect.StingerCast, hit.position, hit.gameObject);
                }
                break;
            case WireKind.Overcharged:
                bool charged = Overcharged.ContainsKey(m.Entity);
                if (m.On && m.Level > 0) Overcharged[m.Entity] = Mathf.Clamp01(m.Level / 100f);
                else
                {
                    Overcharged.Remove(m.Entity);
                    NextBolt.Remove(m.Entity);
                }
                // Charging has its own sound; the charge running out uses the game's.
                if (charged && !Overcharged.ContainsKey(m.Entity) && Lightning.HeadOf(m.Entity) is { } held)
                    Sounds.At(SoundEffect.HoldUpChargeOff, held.position, held.gameObject);
                Sparks(m.Entity);
                break;
            case WireKind.Admin:
                if (m.On == _admin) break;
                _admin = m.On;
                Core.Log.Msg(m.On ? (_tablet ? "You're a Mjolnir admin here: the Mjolnir app is on your tablet." : "You're a Mjolnir admin here; install TabletUILib for the admin app.")
                    : "You're not a Mjolnir admin here.");
                if (_tablet) TabletAdmin(m.On);
                break;
            case WireKind.Odin:
            case WireKind.List:
            case WireKind.Row:
            case WireKind.Note:
                if (_tablet) TabletMessage(m);
                break;
            case WireKind.Explode:
                if (Lightning.HeadOf(m.Entity) is { } blast)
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
        Hands.Tick();
        Bolts();
        Lightning.Tick();
        Mixer.Tick();
    }

    public override void OnApplicationQuit()
    {
        if (!IsServer) Mixer.Shutdown();
    }

    // Apart, so AdminTablet (and TabletUILib) only load when TabletUILib is installed.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void TabletAdmin(bool on) => AdminTablet.Admin(on);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void TabletMessage(WireMessage m)
    {
        switch ((WireKind)m.Kind)
        {
            case WireKind.Odin: AdminTablet.Odin(m.On); break;
            case WireKind.List: AdminTablet.List((int)m.Entity); break;
            case WireKind.Row: AdminTablet.Add(m.Text); break;
            case WireKind.Note: AdminTablet.Note(m.Text); break;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void TabletClear() => AdminTablet.Clear();

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        _admin = false;
        Mixer.Clear();
        if (_tablet) TabletClear();
        FlightView.Clear();
        PullView.Clear();
        Lightning.Clear();
        Overcharged.Clear();
        NextBolt.Clear();
    }
}

internal static class Strikes
{
    public static bool Parse(string text, out Vector3 at)
    {
        at = default;
        var f = (text ?? "").Split(' ');
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (f.Length != 3 || !float.TryParse(f[0], System.Globalization.NumberStyles.Float, inv, out at.x)
            || !float.TryParse(f[1], System.Globalization.NumberStyles.Float, inv, out at.y)
            || !float.TryParse(f[2], System.Globalization.NumberStyles.Float, inv, out at.z)) return false;
        return true;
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

    // Prefix on NetworkRigidbody.LerpAuthorityFromClient: no window of ignoring the server for a flying hammer.
    public static void Lerp(NetworkRigidbody __instance, ref float initialLerp)
    {
        if (Flying.Count > 0 && __instance.Entity != null && Flying.Contains(__instance.Entity.Identifier)) initialLerp = 0.3f;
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

// Holding a hammer its owner called back: our body follows it, keeping the hand where it was on the handle.
internal static class PullView
{
    private const float MaxStep = 0.5f;
    private static uint _entity;
    private static Vector3 _offset;
    private static bool _on;

    public static void Set(uint entity, bool on)
    {
        _on = false;
        if (!on) return;
        var hand = HandOn(entity, out var hammer);
        if (hand == null) return;
        _entity = entity;
        _offset = HandPosition(hand) - hammer.transform.position;
        _on = true;
    }

    public static void Tick()
    {
        if (!_on) return;
        var hand = HandOn(_entity, out var hammer);
        var pc = PlayerController.Current;
        if (hand == null || pc == null)
        {
            _on = false;
            return;
        }
        var step = hammer.transform.position + _offset - HandPosition(hand);
        if (step.sqrMagnitude < 0.0001f) return;
        if (step.sqrMagnitude > MaxStep * MaxStep) step *= MaxStep / step.magnitude;
        pc.LocomotionController.MoveTo(pc.PlayerFeetPosition + step, LocomotionFunction.ForcedLocomotion);
    }

    public static void Clear() => _on = false;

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
