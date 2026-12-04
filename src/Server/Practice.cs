using System.Collections.Generic;
using Alta.Impact;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// Practising at one of the mod's orbs (design section 6b). Each skill has its move, and the practice passes when the
// server sees it done:
// - an Attuned skill: a weapon of its tree's class thrown so it hits (a trial throw, Hits.cs); Ranged's, an arrow
//   loosed from a bow that hits something alive;
// - Stormcaller and Storm Edge: a hammer or axe held straight up under open sky for StormcallerRaiseSeconds;
// - Enchanter and Legendsmith: a hammer struck on an anvil.
// The weapon (and the anvil) to practise with is put in front of the player when they start and taken away when they
// stop. Skills whose move needs what practice can't lend (Stormrider's own tasselled hammer) pass at once.
internal static class Practice
{
    internal enum Move
    {
        AtOnce,
        Throw,
        Shoot,
        Raise,
        Strike,
    }

    private sealed class Session
    {
        public SkillDef Skill;
        public Move Move;
        public bool Done;
        public float RaisedSince = -1f;
        public readonly List<NetworkEntity> Lent = new();
    }

    private const float CheckInterval = 0.1f;
    private static readonly Dictionary<int, Session> Sessions = new();
    private static readonly List<int> Gone = new();
    private const uint ArrowPrefab = 56460;
    private static float _next;

    public static int Count => Sessions.Count;

    public static Move MoveOf(SkillDef s) =>
        s == Skills.AttunedForging || s == Skills.AttunedMelee || s == Skills.AttunedWoodcutting || s == Skills.AttunedMining ? Move.Throw
        : s == Skills.AttunedRanged ? Move.Shoot
        : s == Skills.Stormcaller || s == Skills.StormEdge ? Move.Raise
        : s == Skills.Enchanter || s == Skills.Legendsmith ? Move.Strike
        : Move.AtOnce;

    // The weapon class a skill practises with.
    private static WeaponClass ClassOf(SkillDef s) =>
        s == Skills.AttunedMelee ? WeaponClass.Spear : s == Skills.AttunedWoodcutting || s == Skills.StormEdge ? WeaponClass.Axe
        : s == Skills.AttunedMining ? WeaponClass.Pick : s == Skills.AttunedRanged ? WeaponClass.Bow : WeaponClass.Hammer;

    public static void Tick()
    {
        float now = Time.time;
        if (now < _next) return;
        _next = now + CheckInterval;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            var skill = Skills.Of(player.ProgressionManager?.PracticingOrb?.Skill);
            Sessions.TryGetValue(id, out var s);
            if (s != null && s.Skill != skill)
            {
                End(id, s);
                s = null;
            }
            if (skill == null || player.PlayerController is not { IsAlive: true } pc) continue;
            if (s == null) Sessions[id] = s = Begin(player, pc, skill);
            if (!s.Done && s.Move == Move.Raise) Raise(player, pc, s, now);
        }
        // Anyone gone without stopping.
        Gone.Clear();
        foreach (var pair in Sessions)
            if (!Online(pair.Key)) Gone.Add(pair.Key);
        foreach (var id in Gone) End(id, Sessions[id]);
        Gone.Clear();
    }

    private static Session Begin(Player player, PlayerController pc, SkillDef skill)
    {
        var s = new Session { Skill = skill, Move = MoveOf(skill) };
        Core.Log.Msg($"{player.UserInfo.Username} is practising {skill.Name} ({skill.Tree}): {Describe(s.Move, skill)}.");
        if (s.Move == Move.AtOnce)
        {
            Passed(player, s, "counted at once");
            return s;
        }
        // In front of them, at waist height, to pick up.
        var flat = Vector3.ProjectOnPlane(pc.Head.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        flat.Normalize();
        var at = pc.Head.position + flat * 0.6f + Vector3.down * 0.6f;
        if (s.Move == Move.Strike)
        {
            var anvil = SpawnHelper.Spawn(Forge.AnvilPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at + flat * 0.5f + Vector3.down * 0.3f, Quaternion.LookRotation(flat));
            if (anvil != null) s.Lent.Add(anvil);
        }
        if (s.Move == Move.Shoot)
        {
            // A bow and a few arrows.
            var bow = SpawnHelper.Spawn(Recipes.WoodBow, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.LookRotation(flat));
            if (bow != null) s.Lent.Add(bow);
            for (int i = 0; i < 5; i++)
            {
                var arrow = SpawnHelper.Spawn(ArrowPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.up * (0.15f + 0.05f * i), Quaternion.LookRotation(flat));
                if (arrow != null) s.Lent.Add(arrow);
            }
            return s;
        }
        var weapon = Weapon(ClassOf(skill), at);
        if (weapon != null) s.Lent.Add(weapon.Entity);
        return s;
    }

    private static string Describe(Move move, SkillDef skill) => move switch
    {
        Move.Throw => $"throw the {ClassOf(skill).ToString().ToLowerInvariant()} so it hits",
        Move.Shoot => "loose an arrow from the bow so it hits something alive",
        Move.Raise => $"hold the {ClassOf(skill).ToString().ToLowerInvariant()} straight up under open sky",
        Move.Strike => "strike the anvil with the hammer",
        _ => "counted at once",
    };

    // A practice weapon of the class, iron, assembled.
    private static Pickup Weapon(WeaponClass kind, Vector3 at)
    {
        uint handle = kind == WeaponClass.Spear ? Recipes.SpearShaft : Metals.MjolnirHandle;
        uint head = kind == WeaponClass.Spear ? 13816u : kind == WeaponClass.Axe ? 10056u : kind == WeaponClass.Pick ? 35878u : 43146u;
        var handleEntity = SpawnHelper.Spawn(handle, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
        var headEntity = SpawnHelper.Spawn(head, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.up * 0.3f, Quaternion.identity);
        Forged.Finish(headEntity);
        var handlePart = handleEntity?.CommonPickup?.CraftingPart;
        var headPart = headEntity?.CommonPickup?.CraftingPart;
        if (handlePart == null || headPart == null || !(Commands.Join(handlePart, headPart) || Commands.Join(headPart, handlePart)))
        {
            Core.Log.Warning($"Couldn't put together a practice {kind.ToString().ToLowerInvariant()}.");
            if (handleEntity != null) handleEntity.SceneDestroy();
            if (headEntity != null) headEntity.SceneDestroy();
            return null;
        }
        return handlePart.GetTopLevel()?.Pickup;
    }

    // A weapon of the class held straight up under open sky, long enough.
    private static void Raise(Player player, PlayerController pc, Session s, float now)
    {
        var want = ClassOf(s.Skill);
        bool up = Up(pc, pc.RightController, want) || Up(pc, pc.LeftController, want);
        if (!up)
        {
            s.RaisedSince = -1f;
            return;
        }
        if (s.RaisedSince < 0f) s.RaisedSince = now;
        if (now - s.RaisedSince < Config.RaiseSeconds) return;
        foreach (var hand in new[] { pc.RightController, pc.LeftController })
            if (Hands.Top(hand) is { } held && Up(pc, hand, want)) Wire.SendToAll(WireKind.Bound, held.Entity.Identifier, true);
        Passed(player, s, "the storm answered");
    }

    private static bool Up(PlayerController pc, Controller hand, WeaponClass want)
    {
        if (hand == null || hand.transform.position.y < pc.Head.position.y + Config.BindAboveHead) return false;
        var held = Hands.Top(hand);
        var recipe = held == null ? null : Recipes.Match(held);
        return recipe != null && Metals.DefOf(held, recipe).Class == want && Sky.Open(held.transform.position);
    }

    // From Rites.Hit: a practising smith's hammer struck an anvil.
    public static void Struck(Player smith)
    {
        if (smith?.UserInfo != null && Sessions.TryGetValue(smith.UserInfo.Identifier, out var s) && s.Move == Move.Strike && !s.Done)
            Passed(smith, s, "struck the anvil");
    }

    // From Hits: a practising player's trial throw found its mark.
    public static void Thrown(Player thrower, Definition weapon)
    {
        if (thrower?.UserInfo != null && Sessions.TryGetValue(thrower.UserInfo.Identifier, out var s) && s.Move == Move.Throw && !s.Done
            && weapon != null && weapon.Class == ClassOf(s.Skill))
            Passed(thrower, s, $"a thrown {weapon.Class.ToString().ToLowerInvariant()} hit");
    }

    // From Hits: an arrow hit something. A practising archer's arrow hitting something alive passes Ranged's practice.
    public static void Arrow(ImpactDetector detector, ImpactHitWithTool hit)
    {
        if (hit.Tool?.Pickup is not { } pickup || pickup.GetComponent<global::Arrow>() == null
            || detector.HealthTarget is not { } health || health is PlayerHealth || health.Health <= 0f) return;
        var archer = pickup.LastPlayerInteractor?.NetworkPlayer;
        if (archer?.UserInfo != null && Sessions.TryGetValue(archer.UserInfo.Identifier, out var s) && s.Move == Move.Shoot && !s.Done)
            Passed(archer, s, "an arrow hit");
    }

    public static bool Striking(Player smith) =>
        smith?.UserInfo != null && Sessions.TryGetValue(smith.UserInfo.Identifier, out var s) && s.Move == Move.Strike && !s.Done;

    private static void Passed(Player player, Session s, string how)
    {
        s.Done = true;
        s.Skill.Instance.Executed(player);
        Core.Log.Msg($"{player.UserInfo.Username} passed {s.Skill.Name} ({s.Skill.Tree}) practice: {how}.");
    }

    // What was lent goes, from a hand too.
    private static void End(int id, Session s)
    {
        foreach (var e in s.Lent)
        {
            if (e == null || e.IsBeingDestroyed) continue;
            var pickup = e.CommonPickup;
            if (pickup != null && Hammers.Of(pickup) is { } b) Hammers.Unbind(b, "its practice is over", forget: true);
            e.SceneDestroy();
        }
        s.Lent.Clear();
        Sessions.Remove(id);
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo != null && Sessions.TryGetValue(player.UserInfo.Identifier, out var s)) End(player.UserInfo.Identifier, s);
    }

    private static bool Online(int id)
    {
        foreach (var p in Player.AllPlayers)
            if (p is Player player && player.UserInfo != null && player.UserInfo.Identifier == id) return true;
        return false;
    }
}
