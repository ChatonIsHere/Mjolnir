using System.Collections.Generic;
using System.Globalization;
using Alta.Impact;
using Alta.Networking;
using HarmonyLib;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Enchanted bows (design section 2, Ranged; section 4, Ullr's Bow). The game's own arrows fly on the server once
// loosed, so the server steers them: a postfix on the arrow's flight step turns its velocity toward its target.
// - Attuned: a full draw's arrow homes lightly on a creature near its line.
// - Seeker: a full draw's arrow goes for the creature its archer was looking at, strongly, rising over cover.
// - Pinning Shot: a small creature hit is pinned (held down) for PinSeconds.
// - Arrow Rain: an arrow loosed straight up comes down as a shower on the spot the archer last looked at.
// - Phase Shot: an arrow passes through the first creature it hits.
// - Ullr's Bow: Winter's arrows (a frost circle that slows), wider from rank II with small creatures frozen solid,
//   and from rank III Ullr's hunt (the creature hit leaves a trail its archer sees for HuntSeconds).
internal static class Archery
{
    // A full draw; homing (degrees a second, reach, cone); Seeker's.
    private const float FullDraw = 0.85f, HomeTurn = 70f, HomeReach = 40f, HomeCone = 8f;
    // Seeker's cone is wider up and down: where a head points and where the eyes look differ more that way.
    private const float SeekTurn = 260f, SeekReach = 90f, SeekCone = 6f, SeekVertical = 12f, OverCover = 3f, LiftFadeFrom = 4f, LiftFadeOver = 8f;
    private const float PinMostSize = 2.2f, PinSeconds = 4f, ForgetSeconds = 15f;

    private sealed class Shot
    {
        public Arrow Arrow;
        public Pickup Bow;
        public Rigidbody Body;
        public Player Archer;
        public Definition Def;
        public int Rank;
        public NetworkEntity Target;
        public float Turn, Since;
        public bool Seeker, Pin, Phase, Rain, Seen;
        // Phase Shot: the creature it passed through (so it's hit once), and the velocity to carry on with.
        public NetworkEntity PassedThrough;
        public bool Passing;
        public Vector3 Velocity;
    }

    private static readonly Dictionary<Arrow, Shot> Shots = new();
    private static readonly List<Arrow> Gone = new();
    private static readonly List<Shot> Passing = new();
    // Where each archer last looked at the ground (for Arrow Rain), and when.
    private static readonly Dictionary<int, (Vector3 at, float when)> Gaze = new();
    private static float _nextForget, _nextGaze;
    private static readonly int Ground = LayerMask.GetMask("Default", "Terrain");
    // A test command's archer looks this way as they loose (not where their head points).
    public static Vector3? LookOverride;

    public static int Count => Shots.Count + Passing.Count + Rain.Count + Frost.Count;

    public static void Start()
    {
        Core.Patch(AccessTools.Method(typeof(Shooter), nameof(Shooter.Shoot)), "Bows", typeof(Archery), postfix: nameof(Shoot));
        Core.Patch(AccessTools.Method(typeof(Arrow), "ComplexArrowFlight"), "Guided arrows", typeof(Archery), postfix: nameof(Steer));
        Core.Patch(AccessTools.Method(typeof(Arrow), "SimpleArrowFlight"), "Guided arrows (simple)", typeof(Archery), postfix: nameof(Steer));
        Core.Patch(AccessTools.Method(typeof(Embeddable), "Embed"), "Phase Shot", typeof(Archery), prefix: nameof(Embedding));
    }

    // An arrow loosed (on the server: the archer's game reported it, or the server shot it). Only an attuned bow in its
    // owner's hands, with the skill, does anything.
    private static void Shoot(Shooter __instance, Pickup pickup, float strength) => Core.Guard("arrow loosed", () =>
    {
        var arrow = pickup != null ? pickup.GetComponent<Arrow>() : null;
        if (arrow == null || Shots.ContainsKey(arrow)) return;
        var bowString = __instance.GetComponent<BowString>() ?? __instance.GetComponentInParent<BowString>() ?? __instance.GetComponentInChildren<BowString>();
        var bow = bowString?.Bow?.Pickup;
        var top = bow?.CraftingPart?.GetTopLevel()?.Pickup ?? bow;
        var print = Store.Of(top);
        var archer = pickup.LastPlayerInteractor?.NetworkPlayer;
        if (archer?.UserInfo == null) return;
        // A bow lent for practice counts as an enchanted bow attuned to its archer.
        bool lent = print == null && Practice.Count > 0 && Practice.Lends(archer, top);
        if (!lent && (print is not { Attuned: true } || archer.UserInfo.Identifier != print.Owner)) return;
        var def = lent ? Weapons.Bow : Metals.DefOf(print, null);
        if (!Skills.CanUse(archer, def) || archer.PlayerController is not { } pc) return;
        var s = new Shot
        {
            Arrow = arrow, Bow = bow, Body = pickup.Rigidbody, Archer = archer, Def = def, Rank = lent ? 0 : print.Rank, Since = Time.time,
            Pin = Has(archer, Skills.PinningShot), Phase = Has(archer, Skills.PhaseShot),
        };
        Shots[arrow] = s;
        // A legendary bow's rank: faster arrows.
        if (s.Rank > 0) s.Body.velocity *= Legends.Speed(s.Rank);
        var v = s.Body.velocity;
        // Straight up with Arrow Rain: it comes down as a shower.
        if (Has(archer, Skills.ArrowRain) && v.sqrMagnitude > 1f && v.normalized.y >= 0.93f)
        {
            s.Rain = true;
            RuneMarks.Flare(bow, Futhark.Eihwaz);
            Rain.Start(arrow, archer, RainSpot(archer, pc), def, s.Rank);
            Practice.Did(archer.UserInfo.Identifier, Skills.ArrowRain);
            return;
        }
        if (strength < FullDraw) return;
        var look = LookOverride ?? pc.Head.forward;
        // Seeker needn't see all of it: it goes over cover.
        if (Has(archer, Skills.Seeker) && Targets.Ahead(pc.Head.position, look, SeekReach, SeekCone, SeekVertical, sight: false) is { } seen)
        {
            s.Target = seen;
            s.Turn = SeekTurn;
            s.Seeker = true;
            RuneMarks.Flare(bow, Futhark.Eihwaz);
        }
        else if (Targets.Ahead(s.Body.position, v, HomeReach, HomeCone) is { } near)
        {
            s.Target = near;
            s.Turn = HomeTurn;
        }
        if (s.Target == null)
        {
            if (Config.Debug) Core.Log.Msg($"{archer.UserInfo.Username}'s arrow has no target: {Targets.Explain(pc.Head.position, look, SeekReach)}.");
            return;
        }
        Wire.SendToAll(WireKind.Arrow, arrow.Entity.Identifier, true,
            text: string.Format(CultureInfo.InvariantCulture, "{0},{1:F0}", s.Target.Identifier, s.Turn));
        if (Config.Debug) Core.Log.Msg($"{archer.UserInfo.Username}'s arrow {(s.Seeker ? "seeks" : "homes on")} {s.Target.SafeName} ({strength:P0} drawn).");
    });

    private static bool Has(Player p, SkillDef s) => Skills.Has(p, s) || Odin.IsOn(p);

    // One of Arrow Rain's arrows, loosed: its hits count as the archer's (pinning, Winter's arrows).
    public static void Track(Arrow arrow, Player archer, Definition def, int rank)
    {
        if (arrow == null || archer == null || Shots.ContainsKey(arrow)) return;
        Shots[arrow] = new Shot
        {
            Arrow = arrow, Body = arrow.Rigidbody, Archer = archer, Def = def, Rank = rank, Since = Time.time, Pin = Has(archer, Skills.PinningShot),
        };
    }

    // Each flight step of a guided arrow, after the game's own: turned toward its target, its speed kept. Seeker aims
    // over cover it can't see through.
    private static void Steer(Arrow __instance)
    {
        if (Shots.Count == 0 || !Shots.TryGetValue(__instance, out var s) || s.Body == null) return;
        s.Velocity = s.Body.velocity;
        if (s.Target == null || s.Target.IsBeingDestroyed) return;
        var aim = Targets.AimAt(s.Target);
        // Seeker goes over cover until it has seen its target (so a bump in the ground doesn't make it weave), less so
        // the closer it gets.
        if (s.Seeker && !s.Seen)
        {
            var from = s.Body.transform.position;
            if (Targets.Clear(from, aim, s.Target)) s.Seen = true;
            else aim += Vector3.up * (OverCover * Mathf.Clamp01(((aim - from).magnitude - LiftFadeFrom) / LiftFadeOver));
        }
        // Past it: on as it goes.
        if (!ArrowSteer.Toward(s.Body, aim, s.Turn, Time.fixedDeltaTime))
        {
            if (Config.Debug) Core.Log.Msg($"{s.Archer.UserInfo?.Username}'s arrow passes {s.Target.SafeName} {(aim - s.Body.transform.position).magnitude:F1} m off, at {aim:F1}.");
            s.Target = null;
        }
        s.Velocity = s.Body.velocity;
    }

    // A tool hit something (Hits.ToolHit). An arrow of ours hitting a creature: pinned, frozen, hunted, passed through.
    public static void Hit(ImpactDetector detector, ImpactHitWithTool hit)
    {
        if (Shots.Count == 0 || hit.Tool?.Pickup == null || hit.Tool.Pickup.GetComponent<Arrow>() is not { } arrow
            || !Shots.TryGetValue(arrow, out var s)) return;
        var health = detector.HealthTarget;
        var creature = health?.Entity?.PrefabRoot ?? health?.Entity;
        if (Config.Debug) Core.Log.Msg($"{s.Archer.UserInfo?.Username}'s arrow hit {(creature != null ? creature.SafeName : detector.name)}.");
        // A legendary bow's rank: harder arrows.
        if (s.Rank > 0) hit.Multipliers *= Legends.Damage(s.Rank);
        if (s.Def == Weapons.Ullr)
        {
            Frost.At(hit.Point, s.Archer, s.Rank);
            RuneMarks.Flare(s.Bow, Futhark.Isa);
        }
        if (creature == null || health is PlayerHealth || health.Health <= 0f || creature == s.PassedThrough) return;
        if (s.Def == Weapons.Ullr && s.Rank >= 3) Frost.Hunt(s.Archer, creature);
        if (s.Phase && s.PassedThrough == null && s.Velocity.sqrMagnitude > 1f)
        {
            // On through it: not stuck in it, and away again next step at the speed it had.
            s.PassedThrough = creature;
            s.Passing = true;
            // On past it, straight: what it was steered at is behind it now.
            if (s.Target == creature) s.Target = null;
            Passing.Add(s);
            RuneMarks.Flare(s.Bow, Futhark.Eihwaz);
            if (Config.Debug) Core.Log.Msg($"{s.Archer.UserInfo?.Username}'s arrow passes through {creature.SafeName}.");
            return;
        }
        if (s.Pin && Knockback.Size(creature) <= PinMostSize && (Stun.Hold(creature, PinSeconds) || Stun.Hit(creature, PinSeconds)))
        {
            RuneMarks.Flare(s.Bow, Futhark.Ingwaz);
            if (Config.Debug) Core.Log.Msg($"{s.Archer.UserInfo?.Username}'s arrow pins {creature.SafeName}.");
        }
    }

    // Prefix on Embeddable.Embed: an arrow passing through a creature doesn't stick in it.
    private static bool Embedding(Embeddable __instance)
    {
        if (Passing.Count == 0) return true;
        foreach (var s in Passing)
            if (s.Arrow != null && s.Arrow.gameObject == __instance.gameObject) return false;
        return true;
    }

    public static void Tick(float dt)
    {
        float now = Time.time;
        // Phase Shot: the hit stopped its flight; it goes on, ignoring the creature it passed through.
        foreach (var s in Passing)
        {
            if (s.Arrow == null || s.Body == null || s.PassedThrough == null) continue;
            foreach (var mine in s.Arrow.GetComponentsInChildren<Collider>())
                foreach (var theirs in s.PassedThrough.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(mine, theirs, true);
            s.Body.isKinematic = false;
            s.Arrow.ShootArrowWithVelocity(s.Velocity);
            s.Passing = false;
        }
        Passing.Clear();
        Rain.Tick();
        Frost.Tick(now);
        if (now < _nextForget) return;
        _nextForget = now + 0.5f;
        foreach (var kv in Shots)
        {
            var s = kv.Value;
            if (kv.Key == null || s.Body == null || kv.Key.Entity == null || kv.Key.Entity.IsBeingDestroyed || now - s.Since > ForgetSeconds
                || (!kv.Key.IsInFlight && !s.Passing && now - s.Since > 0.5f))
                Gone.Add(kv.Key);
        }
        foreach (var arrow in Gone)
        {
            var s = Shots[arrow];
            Shots.Remove(arrow);
            if (Config.Debug && s.Body != null)
                Core.Log.Msg($"{s.Archer.UserInfo?.Username}'s arrow came down at {s.Body.position:F1}, "
                    + $"{(s.Archer.PlayerController != null ? (s.Body.position - s.Archer.PlayerController.Head.position).magnitude : 0f):F1} m from its archer"
                    + (s.Target != null ? $", {(s.Body.position - Targets.AimAt(s.Target)).magnitude:F1} m from {s.Target.SafeName}" : "")
                    + (arrow != null && arrow.GetComponent<Embeddable>() is { IsEmbedded: true } em ? $", stuck in {(em.EmbeddedEntity != null ? em.EmbeddedEntity.SafeName : "the ground")}." : "."));
            if (s.Target != null && arrow != null && arrow.Entity != null) Wire.SendToAll(WireKind.Arrow, arrow.Entity.Identifier, false);
        }
        Gone.Clear();
    }

    // Each frame: where archers holding an attuned bow with Arrow Rain are looking on the ground (not up at the sky).
    public static void Look()
    {
        float now = Time.time;
        if (now < _nextGaze) return;
        _nextGaze = now + 0.25f;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null || player.PlayerController is not { } pc || !Has(player, Skills.ArrowRain)) continue;
            var head = pc.Head;
            if (head.forward.y > 0.5f) continue;
            // The ground and buildings only, from a step ahead: not the archer's own body or what they hold.
            if (Physics.Raycast(head.position + head.forward, head.forward, out var hit, 120f, Ground, QueryTriggerInteraction.Ignore))
                Gaze[player.UserInfo.Identifier] = (hit.point, now);
        }
    }

    // The spot the archer last looked at within 10 s, or 25 m ahead of them.
    private static Vector3 RainSpot(Player archer, PlayerController pc)
    {
        if (Gaze.TryGetValue(archer.UserInfo.Identifier, out var g) && Time.time - g.when <= 10f) return g.at;
        var ahead = pc.Head.forward;
        ahead.y = 0f;
        return pc.PlayerFeetPosition + (ahead.sqrMagnitude > 0.01f ? ahead.normalized : Vector3.forward) * 25f;
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) Gaze.Remove(player.UserInfo.Identifier);
    }
}
