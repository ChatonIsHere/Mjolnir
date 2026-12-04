using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Alta.Networking.Scripts.Player;
using UnityEngine;

namespace Runeforged;

// One of the mod's skills. It does nothing on unlock: the server checks who has it when it matters.
public class RuneforgedSkill : ProfessionSkill
{
    // Raised so a player practising the orb can buy it (the host's CanOnlyBuySkillsAfterPracticing).
    public void Executed(IPlayer player) => ExecuteSkill(player);

    internal void SetHash(uint value) => hash = (int)value;
}

// A skill in the registry: where it sits in which tree, what it costs and what comes before it. Each is its own game
// skill with one slot, so each has its own orb.
internal sealed class SkillDef
{
    public string Name;
    public ProgressionPath Tree;
    // Both 1-65535, as CustomSkillsAPI asks, and checked against the game's own at startup.
    public uint SkillHash, SlotHash;
    public uint Cost;
    // On the shrine: (depth, across, up), up from the table.
    public Vector3 Position;
    // The skill before it: one of ours, or else a game slot found in the tree; neither, it's a root.
    public SkillDef After;
    public System.Func<ProfessionSkillTree, ProgressionSlot> AfterGame;

    public RuneforgedSkill Instance;
    public ProgressionSlot Slot;

    // Its icon's name (assets/icons/Skill_<this>.png): an Attuned skill's names its tree.
    public string IconName => (Name == "Attuned" ? Name + Tree : Name).Replace(" ", "").Replace("'", "");

    public override string ToString() => Name;
}

// Every skill the mod adds, put in the game's trees through CustomSkillsAPI. Runs on both sides, so every client
// builds the same trees as the server.
internal enum PracticeMove
{
    AtOnce,
    Throw,
    Shoot,
    Raise,
    Strike,
    Did,
}

internal static class Skills
{
    // Positions are (depth, across, up) on each shrine, up from the table; the game's own skills there are listed by
    // `runeforged tree <path>`. Ours sit in clear space above the table. Hashes are 482xx (skills 4820x/4821x, slots
    // 4822x/4823x), checked against the game's at startup. Costs: Attuned 1, the next level 1, the one after 2.

    // Forging: enchanted hammers. Heartcall is at (0, 0.24, 0), its Ember and Furor up and out, Power Strike Plus at (0, 0, 0.35).
    public static readonly SkillDef AttunedForging = Attuned(ProgressionPath.Forging, 48201, 48221, new Vector3(0f, 0.16f, 0.45f));

    // Raise an attuned hammer straight up and hold it: lightning charges it (was Thor).
    public static readonly SkillDef Stormcaller = new()
    {
        Name = "Stormcaller", Tree = ProgressionPath.Forging, SkillHash = 48202, SlotHash = 48222, Cost = 1,
        Position = new Vector3(0f, 0.32f, 0.55f), After = AttunedForging,
    };

    // Spin a tasselled hammer and thrust to fly.
    public static readonly SkillDef Stormrider = new()
    {
        Name = "Stormrider", Tree = ProgressionPath.Forging, SkillHash = 48203, SlotHash = 48223, Cost = 2,
        Position = new Vector3(0f, 0.50f, 0.46f), After = Stormcaller,
    };

    // The smithing branch, beside the hammer branch: forge enchanted weapons (the enchanting rite).
    public static readonly SkillDef Enchanter = new()
    {
        Name = "Enchanter", Tree = ProgressionPath.Forging, SkillHash = 48209, SlotHash = 48229, Cost = 2,
        Position = new Vector3(0f, -0.18f, 0.55f), After = AttunedForging,
    };

    // Forge legendary weapons (the legendary rite); also lets a smith attune to and use every class's basic magic.
    public static readonly SkillDef Legendsmith = new()
    {
        Name = "Legendsmith", Tree = ProgressionPath.Forging, SkillHash = 48210, SlotHash = 48230, Cost = 3,
        Position = new Vector3(0f, -0.36f, 0.62f), After = Enchanter,
    };

    // Melee: enchanted spears and swords.
    public static readonly SkillDef AttunedMelee = Attuned(ProgressionPath.Melee, 48204, 48224, new Vector3(0f, 0.05f, 0.45f));

    // Melee's spear branches. The game's own Melee skills sit at across -0.41 to 0.52, up 0 to 0.23; Attuned at (0, 0.05, 0.45).
    // A thrown spear pins a small creature where it lands.
    public static readonly SkillDef Skewer = new()
    {
        Name = "Skewer", Tree = ProgressionPath.Melee, SkillHash = 48211, SlotHash = 48231, Cost = 1,
        Position = new Vector3(0f, 0.25f, 0.62f), After = AttunedMelee,
    };

    // Plant the spear butt-down and hold it forward: a creature that runs onto it is hurt and stopped.
    public static readonly SkillDef Brace = new()
    {
        Name = "Brace", Tree = ProgressionPath.Melee, SkillHash = 48212, SlotHash = 48232, Cost = 1,
        Position = new Vector3(0f, -0.15f, 0.62f), After = AttunedMelee,
    };

    // Plant the spear ahead and push off it: over a small gap or up onto a ledge.
    public static readonly SkillDef Vault = new()
    {
        Name = "Vault", Tree = ProgressionPath.Melee, SkillHash = 48213, SlotHash = 48233, Cost = 2,
        Position = new Vector3(0f, -0.25f, 0.85f), After = Brace,
    };

    // Call the spear back while it's stuck in a creature: the creature comes too, or you go to it if it's too heavy.
    public static readonly SkillDef Harpoon = new()
    {
        Name = "Harpoon", Tree = ProgressionPath.Melee, SkillHash = 48214, SlotHash = 48234, Cost = 2,
        Position = new Vector3(0f, 0.35f, 0.85f), After = Skewer,
    };

    // Woodcutting: enchanted axes.
    public static readonly SkillDef AttunedWoodcutting = Attuned(ProgressionPath.Woodcutting, 48205, 48225, new Vector3(0f, -0.30f, 0.30f));

    // Raise an attuned axe to the sky: lightning charges it, as Stormcaller does a hammer.
    public static readonly SkillDef StormEdge = new()
    {
        Name = "Storm Edge", Tree = ProgressionPath.Woodcutting, SkillHash = 48206, SlotHash = 48226, Cost = 1,
        Position = new Vector3(0f, -0.30f, 0.55f), After = AttunedWoodcutting,
    };

    // Woodcutting's throwing branches. The game's own sit at across -0.33 to 0.58, up 0 to 0.35.
    // A hard throw fells the standing trees in its way and flies on.
    public static readonly SkillDef Feller = new()
    {
        Name = "Feller", Tree = ProgressionPath.Woodcutting, SkillHash = 48215, SlotHash = 48235, Cost = 1,
        Position = new Vector3(0f, -0.52f, 0.48f), After = AttunedWoodcutting,
    };

    // A thrown hit on a felled tree splits it.
    public static readonly SkillDef Splitter = new()
    {
        Name = "Splitter", Tree = ProgressionPath.Woodcutting, SkillHash = 48216, SlotHash = 48236, Cost = 1,
        Position = new Vector3(0f, -0.10f, 0.62f), After = AttunedWoodcutting,
    };

    // A tree felled by your throw hurts the creatures it falls on.
    public static readonly SkillDef Timber = new()
    {
        Name = "Timber", Tree = ProgressionPath.Woodcutting, SkillHash = 48217, SlotHash = 48237, Cost = 2,
        Position = new Vector3(0f, -0.62f, 0.72f), After = Feller,
    };

    // Calling the axe back drags a felled tree lying by it along too.
    public static readonly SkillDef WoodsmansCall = new()
    {
        Name = "Woodsman's Call", Tree = ProgressionPath.Woodcutting, SkillHash = 48218, SlotHash = 48238, Cost = 2,
        Position = new Vector3(0f, -0.15f, 0.85f), After = Splitter,
    };

    // Thrown sidearm, spinning flat, it curves round and comes home.
    public static readonly SkillDef Boomerang = new()
    {
        Name = "Boomerang", Tree = ProgressionPath.Woodcutting, SkillHash = 48219, SlotHash = 48239, Cost = 2,
        Position = new Vector3(0f, -0.40f, 0.80f), After = Feller,
    };

    // Ranged: enchanted bows. The game's Ranged skills sit at across -0.31 to 0.55, up -0.09 to 0.55 (Lightbeam at
    // (0, 0, 0.55)); ours go above them.
    public static readonly SkillDef AttunedRanged = Attuned(ProgressionPath.Ranged, 48207, 48227, new Vector3(0f, -0.20f, 0.62f));

    // A full draw's arrow curves round cover to the creature you looked at as you loosed it.
    public static readonly SkillDef Seeker = new()
    {
        Name = "Seeker", Tree = ProgressionPath.Ranged, SkillHash = 48240, SlotHash = 48260, Cost = 1,
        Position = new Vector3(0f, -0.42f, 0.74f), After = AttunedRanged,
    };

    // An arrow pins a small creature where it's hit.
    public static readonly SkillDef PinningShot = new()
    {
        Name = "Pinning Shot", Tree = ProgressionPath.Ranged, SkillHash = 48241, SlotHash = 48261, Cost = 1,
        Position = new Vector3(0f, 0.02f, 0.78f), After = AttunedRanged,
    };

    // An arrow loosed straight up comes down as a shower on the spot you looked at.
    public static readonly SkillDef ArrowRain = new()
    {
        Name = "Arrow Rain", Tree = ProgressionPath.Ranged, SkillHash = 48242, SlotHash = 48262, Cost = 2,
        Position = new Vector3(0f, -0.30f, 0.92f), After = Seeker,
    };

    // An arrow passes through the first creature and carries on.
    public static readonly SkillDef PhaseShot = new()
    {
        Name = "Phase Shot", Tree = ProgressionPath.Ranged, SkillHash = 48243, SlotHash = 48263, Cost = 2,
        Position = new Vector3(0f, 0.14f, 0.94f), After = PinningShot,
    };

    // Mining: enchanted picks. The game's Mining skills sit at across -0.54 to 0.44, up -0.11 to 0.40.
    public static readonly SkillDef AttunedMining = Attuned(ProgressionPath.Mining, 48208, 48228, new Vector3(0f, 0.10f, 0.50f));

    // A thrown pick that hits ore bores on through it, mining every boulder along its line.
    public static readonly SkillDef VeinSplitter = new()
    {
        Name = "Vein Splitter", Tree = ProgressionPath.Mining, SkillHash = 48244, SlotHash = 48264, Cost = 1,
        Position = new Vector3(0f, -0.14f, 0.64f), After = AttunedMining,
    };

    // Throw the pick into rock and call it while gripping: you're pulled to it.
    public static readonly SkillDef Grapple = new()
    {
        Name = "Grapple", Tree = ProgressionPath.Mining, SkillHash = 48245, SlotHash = 48265, Cost = 1,
        Position = new Vector3(0f, 0.34f, 0.62f), After = AttunedMining,
    };

    // Slam the pick into the ground: a shockwave stuns creatures near and loosens ore.
    public static readonly SkillDef Tremor = new()
    {
        Name = "Tremor", Tree = ProgressionPath.Mining, SkillHash = 48246, SlotHash = 48266, Cost = 2,
        Position = new Vector3(0f, 0.40f, 0.84f), After = Grapple,
    };

    // Holding the pick, loose ore and gems near drift to your feet.
    public static readonly SkillDef Lodestone = new()
    {
        Name = "Lodestone", Tree = ProgressionPath.Mining, SkillHash = 48247, SlotHash = 48267, Cost = 2,
        Position = new Vector3(0f, -0.26f, 0.84f), After = VeinSplitter,
    };

    // In order: each after the ones it needs.
    public static readonly SkillDef[] All =
    {
        AttunedForging, Stormcaller, Stormrider, Enchanter, Legendsmith,
        AttunedMelee, Skewer, Brace, Vault, Harpoon,
        AttunedWoodcutting, StormEdge, Feller, Splitter, Timber, WoodsmansCall, Boomerang,
        AttunedRanged, Seeker, PinningShot, ArrowRain, PhaseShot,
        AttunedMining, VeinSplitter, Grapple, Tremor, Lodestone,
    };

    // A shrine's Attuned: a root, needing nothing first.
    private static SkillDef Attuned(ProgressionPath tree, uint skill, uint slot, Vector3 at) =>
        new() { Name = "Attuned", Tree = tree, SkillHash = skill, SlotHash = slot, Cost = 1, Position = at };

    public static SkillDef Attuned(Shrine shrine) => shrine switch
    {
        Shrine.Melee => AttunedMelee,
        Shrine.Woodcutting => AttunedWoodcutting,
        Shrine.Ranged => AttunedRanged,
        Shrine.Mining => AttunedMining,
        _ => AttunedForging,
    };

    // May attune to this weapon and use its magic: its shrine's Attuned, or Legendsmith.
    public static bool CanUse(Player player, Definition weapon) => Has(player, Attuned(weapon.Shrine)) || Has(player, Legendsmith);

    // The skill that charges this weapon with lightning: Storm Edge for axes, Stormcaller for hammers and spears; none
    // for picks (and bows, which are never thrown).
    public static SkillDef Charger(Definition weapon) => weapon.Class switch
    {
        WeaponClass.Axe => StormEdge,
        WeaponClass.Pick or WeaponClass.Bow => null,
        _ => Stormcaller,
    };

    // The practice area: Heartcall's Training Hammer and Power Hit's Leveling Dummy.
    public const uint TrainingHammer = 47018;
    public const uint LevelingDummy = 44224;

    private static readonly AccessTools.FieldRef<ProfessionSkill, List<PositionedNetworkPrefab>> Dynamic =
        AccessTools.FieldRefAccess<ProfessionSkill, List<PositionedNetworkPrefab>>("dynamicContentPrefabs");
    private static readonly AccessTools.FieldRef<ProfessionSkill, List<PositionedStaticPrefab>> Static =
        AccessTools.FieldRefAccess<ProfessionSkill, List<PositionedStaticPrefab>>("staticContentPrefabs");
    private static readonly AccessTools.FieldRef<PositionedNetworkPrefab, SerializedSavedDynamicObject> Saved =
        AccessTools.FieldRefAccess<PositionedNetworkPrefab, SerializedSavedDynamicObject>("savedDynamicObject");

    // How many were added (all or none).
    public static int Added { get; private set; }

    public static void Register() => CustomSkillsAPI.Core.SetUpProgressionSlots += Add;

    private static void Add() => Core.Guard("skill setup", () =>
    {
        // The prefabs are in by now: spear heads made to snap on.
        Core.Guard("spears", Spears.Apply);
        foreach (var s in All)
        {
            var tree = ProfessionSkillTree.GetProfessionTree(s.Tree);
            if (tree == null)
            {
                Core.Log.Error($"No {s.Tree} tree, so the Runeforged skills aren't added.");
                return;
            }
            if (s.AfterGame != null && s.AfterGame(tree) == null)
            {
                Core.Log.Error($"Couldn't find the skill {s.Name} comes after, so the Runeforged skills aren't added. {s.Tree} slots: "
                    + string.Join(", ", tree.Slots.Select(x => $"{x.Name} ({x.Hash})")));
                return;
            }
            if (ProfessionSkill.All.Any(x => x.Hash == s.SkillHash) || tree.GetSlot(s.SlotHash, out _))
            {
                Core.Log.Error($"Skill hash {s.SkillHash} or slot hash {s.SlotHash} ({s.Name}) is already taken, so the Runeforged skills aren't added.");
                return;
            }
        }
        var glyph = Glyph();
        var props = PracticeProps();
        foreach (var s in All)
        {
            var skill = ScriptableObject.CreateInstance<RuneforgedSkill>();
            skill.name = s.Name == "Attuned" ? $"Attuned ({s.Tree})" : s.Name;
            skill.hideFlags = HideFlags.DontUnloadUnusedAsset;
            skill.SetHash(s.SkillHash);
            // The testing area loops over both lists, so neither may be null.
            Static(skill) = new List<PositionedStaticPrefab>();
            Dynamic(skill) = new List<PositionedNetworkPrefab>(props);
            // The practice area's pictures: the move Practice.cs checks for, step by step.
            CustomSkillsAPI.Core.AddProfessionSkill(skill, PracticePictures(PictureNames(s)));
            var after = new List<uint>();
            if (s.After != null) after.Add(s.After.SlotHash);
            else if (s.AfterGame != null) after.Add(s.AfterGame(ProfessionSkillTree.GetProfessionTree(s.Tree)).Hash);
            var icon = Picture($"Runeforged.Skill_{s.IconName}.png", $"Glyph_Runeforged_{s.IconName}") ?? glyph;
            s.Slot = CustomSkillsAPI.Core.AddProgressionSlot(skill, s.Name, s.Cost, after, s.SlotHash, s.Position, s.Tree, icon);
            s.Instance = skill;
            Core.Log.Msg($"Added {s.Name} to the {s.Tree} tree {(after.Count == 0 ? "as a root" : $"after {after[0]}")}, cost {s.Cost}.");
        }
        Added = All.Length;
    });

    // The skill this game skill is, or null (one of the game's own).
    public static SkillDef Of(ProfessionSkill skill)
    {
        if (skill == null) return null;
        foreach (var s in All)
            if (s.Instance == skill) return s;
        return null;
    }

    // The skill of the orb they're practising, if it's one of ours.
    public static SkillDef Practising(Player player) => Of(player?.ProgressionManager?.PracticingOrb?.Skill);

    // Has it, owned or lent while practising its orb.
    public static bool Has(Player player, SkillDef s) =>
        s?.Instance != null && player?.ProgressionManager != null && player.ProgressionManager.SkillUnlocked(s.Instance);

    // Owned for real, as opposed to lent while practising.
    public static bool Owns(Player player, SkillDef s) =>
        Has(player, s) && player.ProgressionManager.IsSlotAvailable(s.Slot) is SkillStatus.Owned or SkillStatus.OwnedLocked
            or SkillStatus.TestingOwned or SkillStatus.TestingLockedOwned;

    // The orb's glyph for a skill with no icon of its own, embedded in the mod. Null (the game's fallback) if it won't load.
    private static Texture2D Glyph() => Picture("Runeforged.Glyph.png", "Glyph_Runeforged");

    // Each skill's practice move (Practice.cs runs them):
    // - Throw: the practice weapon of its class thrown so it hits; Shoot: an arrow from the practice bow that hits
    //   something alive;
    // - Raise: the hammer or axe held straight up under open sky; Strike: a hammer struck on an anvil;
    // - Did: the skill itself done with the practice weapon (a brace, a vault, a curving throw, a shower of arrows...);
    // - AtOnce: passes as soon as it starts (Stormrider needs your own tasselled hammer).
    public static PracticeMove MoveOf(SkillDef s) =>
        s == Stormcaller || s == StormEdge ? PracticeMove.Raise
        : s == Enchanter || s == Legendsmith ? PracticeMove.Strike
        : s == Stormrider ? PracticeMove.AtOnce
        : s == Brace || s == Vault || s == Boomerang || s == ArrowRain || s == Grapple || s == Tremor || s == VeinSplitter || s == Lodestone ? PracticeMove.Did
        : s.Tree == ProgressionPath.Ranged ? PracticeMove.Shoot
        : PracticeMove.Throw;

    // The weapon class a skill practises with: its tree's (Forging's are hammers, Storm Edge an axe).
    public static WeaponClass PracticeClass(SkillDef s) => s.Tree switch
    {
        ProgressionPath.Melee => WeaponClass.Spear,
        ProgressionPath.Woodcutting => WeaponClass.Axe,
        ProgressionPath.Mining => WeaponClass.Pick,
        ProgressionPath.Ranged => WeaponClass.Bow,
        _ => WeaponClass.Hammer,
    };

    // Each skill's practice pictures: throw it so it hits, shoot so it hits, hold it up for the storm, strike the
    // anvil; a skill done for real shows its own icon. Skills that pass at once have none.
    private static string[] PictureNames(SkillDef s) => MoveOf(s) switch
    {
        PracticeMove.Raise => s == StormEdge ? new[] { "Practice_RaiseAxe1", "Practice_RaiseAxe2" } : new[] { "Practice_RaiseHammer1", "Practice_RaiseHammer2" },
        PracticeMove.Strike => new[] { "Practice_Strike1", "Practice_Strike2" },
        PracticeMove.Did => new[] { "Skill_" + s.IconName },
        PracticeMove.Shoot => new[] { "Practice_ShootBow", "Practice2" },
        PracticeMove.Throw => new[]
        {
            PracticeClass(s) switch
            {
                WeaponClass.Spear => "Practice_ThrowSpear", WeaponClass.Axe => "Practice_ThrowAxe", WeaponClass.Pick => "Practice_ThrowPick", _ => "Practice1",
            },
            "Practice2",
        },
        _ => new string[0],
    };

    // The practice area's pictures, in order. Any that won't load are left out.
    private static Sprite[] PracticePictures(string[] names)
    {
        var sprites = new List<Sprite>();
        foreach (var name in names)
        {
            var texture = Picture($"Runeforged.{name}.png", $"Runeforged_{name}");
            if (texture == null) continue;
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width);
            sprite.name = texture.name;
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            sprites.Add(sprite);
        }
        return sprites.ToArray();
    }

    private static Texture2D Picture(string resource, string name)
    {
        using var stream = typeof(Skills).Assembly.GetManifestResourceStream(resource);
        if (stream == null) return null;
        var bytes = new byte[stream.Length];
        int read = 0;
        while (read < bytes.Length) read += stream.Read(bytes, read, bytes.Length - read);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
        return texture.LoadImage(bytes) ? texture : null;
    }

    // The first placement of each prop found in any skill's practice area.
    private static List<PositionedNetworkPrefab> PracticeProps()
    {
        var props = new List<PositionedNetworkPrefab>();
        foreach (uint want in new[] { TrainingHammer, LevelingDummy })
            foreach (var other in ProfessionSkill.All)
            {
                var placed = other.DynamicContentPrefabs?.FirstOrDefault(p => p != null && Saved(p)?.Hash == want);
                if (placed == null) continue;
                props.Add(placed);
                break;
            }
        if (props.Count < 2) Core.Log.Warning($"Found {props.Count} of the 2 practice props for the Runeforged testing areas.");
        return props;
    }
}
