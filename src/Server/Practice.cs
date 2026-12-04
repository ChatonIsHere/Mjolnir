using System.Collections.Generic;
using Alta.Impact;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// Practising at one of the mod's orbs (design section 6b). Each skill has its move (Skills.MoveOf), and the practice
// passes when the server sees it done. The weapon to practise with (and an anvil, a boulder or loose ore) is put in
// front of the player when they start and taken away when they stop. A lent hammer, spear, axe or pick is bound to them
// for the whole practice (Bound.Lent), so the skill being practised works with it; a lent bow counts as attuned to them.
internal static class Practice
{
    private sealed class Session
    {
        public SkillDef Skill;
        public PracticeMove Move;
        public Pickup Bow;
        public bool Done;
        public float RaisedSince = -1f;
        public readonly List<NetworkEntity> Lent = new();
    }

    private const float CheckInterval = 0.1f;
    private static readonly Dictionary<int, Session> Sessions = new();
    private static readonly List<int> Gone = new();
    // Players practising without an orb (the console's rf practise), for testing.
    private static readonly Dictionary<int, SkillDef> Standing = new();
    private const uint ArrowPrefab = 56460;
    private static float _next;

    public static int Count => Sessions.Count;

    private static WeaponClass ClassOf(SkillDef s) => Skills.PracticeClass(s);

    public static void Tick()
    {
        float now = Time.time;
        if (now < _next) return;
        _next = now + CheckInterval;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            var skill = Skills.Of(player.ProgressionManager?.PracticingOrb?.Skill) ?? (Standing.TryGetValue(id, out var standing) ? standing : null);
            Sessions.TryGetValue(id, out var s);
            if (s != null && s.Skill != skill)
            {
                End(id, s);
                s = null;
            }
            if (skill == null || player.PlayerController is not { IsAlive: true } pc) continue;
            if (s == null) Sessions[id] = s = Begin(player, pc, skill);
            if (!s.Done && s.Move == PracticeMove.Raise) Raise(player, pc, s, now);
            Answer(pc, pc.RightController, id);
            Answer(pc, pc.LeftController, id);
        }
        // Anyone gone without stopping.
        Gone.Clear();
        foreach (var pair in Sessions)
            if (!Online(pair.Key)) Gone.Add(pair.Key);
        foreach (var id in Gone) End(id, Sessions[id]);
        Gone.Clear();
    }

    // A lent weapon answers the hand holding it.
    private static void Answer(PlayerController pc, Controller hand, int id)
    {
        if (Hammers.Of(Hands.Top(hand)) is { Lent: true } lent && lent.Owner == id) lent.Hand = Hands.Of(pc, hand) ?? lent.Hand;
    }

    private static Session Begin(Player player, PlayerController pc, SkillDef skill)
    {
        var s = new Session { Skill = skill, Move = Skills.MoveOf(skill) };
        Core.Log.Msg($"{player.UserInfo.Username} is practising {skill.Name} ({skill.Tree}): {Describe(s.Move, skill)}.");
        if (s.Move == PracticeMove.AtOnce)
        {
            Passed(player, s, "counted at once");
            return s;
        }
        // In front of them, at waist height, to pick up.
        var flat = Vector3.ProjectOnPlane(pc.Head.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        flat.Normalize();
        var at = pc.Head.position + flat * 0.6f + Vector3.down * 0.6f;
        if (s.Move == PracticeMove.Strike)
        {
            var anvil = SpawnHelper.Spawn(Forge.AnvilPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at + flat * 0.5f + Vector3.down * 0.3f, Quaternion.LookRotation(flat));
            if (anvil != null) s.Lent.Add(anvil);
        }
        if (ClassOf(skill) == WeaponClass.Bow)
        {
            // A bow and a few arrows.
            var bow = SpawnHelper.Spawn(Recipes.WoodBow, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.LookRotation(flat));
            if (bow != null)
            {
                s.Lent.Add(bow);
                s.Bow = bow.CommonPickup;
            }
            for (int i = 0; i < 5; i++)
            {
                var arrow = SpawnHelper.Spawn(ArrowPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.up * (0.15f + 0.05f * i), Quaternion.LookRotation(flat));
                if (arrow != null) s.Lent.Add(arrow);
            }
            return s;
        }
        var weapon = Weapon(ClassOf(skill), at);
        if (weapon == null) return s;
        s.Lent.Add(weapon.Entity);
        if (Recipes.Match(weapon) is { } recipe)
            Hammers.Bind(player.UserInfo.Identifier, player.UserInfo.Username, Hand.Right, weapon, recipe, trial: true).Lent = true;
        // Something to use it on: a boulder to mine, loose ore to draw in.
        var ahead = Ground(pc.PlayerFeetPosition + flat * 2.5f);
        if (skill == Skills.AttunedMining || skill == Skills.VeinSplitter)
            Lend(s, SpawnHelper.Spawn(Mining.PracticeBoulder, SpawnData.Default, (Alta.Chunks.Chunk)null, ahead, Quaternion.identity));
        if (skill == Skills.Lodestone)
            for (int i = 0; i < 3; i++)
                Lend(s, SpawnHelper.Spawn(Mining.PracticeOre, SpawnData.Default, (Alta.Chunks.Chunk)null, ahead + new Vector3(0.3f * i, 0.3f, 0f), Quaternion.identity));
        return s;
    }

    private static void Lend(Session s, NetworkEntity e)
    {
        if (e != null) s.Lent.Add(e);
    }

    private static Vector3 Ground(Vector3 at) =>
        Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point : at;

    private static string Describe(PracticeMove move, SkillDef skill) => move switch
    {
        PracticeMove.Throw => $"throw the {ClassOf(skill).ToString().ToLowerInvariant()} so it hits",
        PracticeMove.Shoot => "loose an arrow from the bow so it hits something alive",
        PracticeMove.Raise => $"hold the {ClassOf(skill).ToString().ToLowerInvariant()} straight up under open sky",
        PracticeMove.Strike => "strike the anvil with the hammer",
        PracticeMove.Did => $"do it with the {ClassOf(skill).ToString().ToLowerInvariant()}",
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
        if (smith?.UserInfo != null && Sessions.TryGetValue(smith.UserInfo.Identifier, out var s) && s.Move == PracticeMove.Strike && !s.Done)
            Passed(smith, s, "struck the anvil");
    }

    // From Hits: a practising player's trial throw found its mark.
    public static void Thrown(Player thrower, Definition weapon)
    {
        if (thrower?.UserInfo != null && Sessions.TryGetValue(thrower.UserInfo.Identifier, out var s) && s.Move == PracticeMove.Throw && !s.Done
            && weapon != null && weapon.Class == ClassOf(s.Skill))
            Passed(thrower, s, $"a thrown {weapon.Class.ToString().ToLowerInvariant()} hit");
    }

    // From Hits: an arrow hit something. A practising archer's arrow hitting something alive passes Ranged's practice.
    public static void Arrow(ImpactDetector detector, ImpactHitWithTool hit)
    {
        if (hit.Tool?.Pickup is not { } pickup || pickup.GetComponent<global::Arrow>() == null
            || detector.HealthTarget is not { } health || health is PlayerHealth || health.Health <= 0f) return;
        var archer = pickup.LastPlayerInteractor?.NetworkPlayer;
        if (archer?.UserInfo != null && Sessions.TryGetValue(archer.UserInfo.Identifier, out var s) && s.Move == PracticeMove.Shoot && !s.Done)
            Passed(archer, s, "an arrow hit");
    }

    // The skill being practised was done (its own code says so): passes that practice.
    public static void Did(int player, SkillDef skill)
    {
        if (Sessions.TryGetValue(player, out var s) && s.Skill == skill && s.Move == PracticeMove.Did && !s.Done && RuneMarks.Online(player) is { } who)
            Passed(who, s, $"{skill.Name} done");
    }

    // A bow lent to this archer for practice: it counts as an enchanted bow attuned to them.
    public static bool Lends(Player archer, Pickup bow) =>
        bow != null && archer?.UserInfo != null && Sessions.TryGetValue(archer.UserInfo.Identifier, out var s) && s.Bow == bow;

    public static bool Striking(Player smith) =>
        smith?.UserInfo != null && Sessions.TryGetValue(smith.UserInfo.Identifier, out var s) && s.Move == PracticeMove.Strike && !s.Done;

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

    // The console's rf practise: practise this skill as if at its orb (null: stop).
    public static void Stand(Player player, SkillDef skill)
    {
        if (skill == null) Standing.Remove(player.UserInfo.Identifier);
        else Standing[player.UserInfo.Identifier] = skill;
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) Standing.Remove(player.UserInfo.Identifier);
        if (player?.UserInfo != null && Sessions.TryGetValue(player.UserInfo.Identifier, out var s)) End(player.UserInfo.Identifier, s);
    }

    private static bool Online(int id)
    {
        foreach (var p in Player.AllPlayers)
            if (p is Player player && player.UserInfo != null && player.UserInfo.Identifier == id) return true;
        return false;
    }
}
