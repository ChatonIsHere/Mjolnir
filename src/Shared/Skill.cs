using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Alta.Networking.Scripts.Player;
using UnityEngine;

namespace Runeforged;

// The Mjolnir skill itself does nothing on unlock: the server checks who owns it when they bind, throw or recall.
public class MjolnirSkill : ProfessionSkill
{
    // Raised so a player practising the orb can buy it (the host's CanOnlyBuySkillsAfterPracticing).
    public void Executed(IPlayer player) => ExecuteSkill(player);

    internal void SetHash(uint value) => hash = (int)value;
}

// Puts the skill in the Forging tree, after Heartcall, through CustomSkillsAPI. Runs on both sides,
// so every client builds the same tree as the server.
internal static class Skill
{
    // Both 1-65535, as CustomSkillsAPI asks, and checked against the game's own at startup.
    public const uint SkillHash = 47151;
    public const uint SlotHash = 47152;
    public const uint Cost = 2;
    public const string Name = "Mjolnir";
    // The slots: Worthy, then Thor after it. Thor is a second slot for the same skill, so owning both is level 2.
    public const string WorthyName = "Worthy";
    public const uint ThorSlotHash = 47153;
    public const uint ThorCost = 1;
    public const string ThorName = "Thor";
    // Thor flight: spin a strapped hammer and thrust to fly. A third slot, beside Thor (it needs Thor).
    public const uint FlightSlotHash = 47154;
    public const uint FlightCost = 1;
    public const string FlightName = "Stormrider";

    // The practice area: Heartcall's Training Hammer and Power Hit's Leveling Dummy.
    public const uint TrainingHammer = 47018;
    public const uint LevelingDummy = 44224;

    private static readonly AccessTools.FieldRef<ProfessionSkill, List<PositionedNetworkPrefab>> Dynamic =
        AccessTools.FieldRefAccess<ProfessionSkill, List<PositionedNetworkPrefab>>("dynamicContentPrefabs");
    private static readonly AccessTools.FieldRef<ProfessionSkill, List<PositionedStaticPrefab>> Static =
        AccessTools.FieldRefAccess<ProfessionSkill, List<PositionedStaticPrefab>>("staticContentPrefabs");
    private static readonly AccessTools.FieldRef<PositionedNetworkPrefab, SerializedSavedDynamicObject> Saved =
        AccessTools.FieldRefAccess<PositionedNetworkPrefab, SerializedSavedDynamicObject>("savedDynamicObject");

    public static MjolnirSkill Instance { get; private set; }
    public static ProgressionSlot Slot { get; private set; }
    public static ProgressionSlot ThorSlot { get; private set; }
    public static ProgressionSlot FlightSlot { get; private set; }

    public static void Register() => CustomSkillsAPI.Core.SetUpProgressionSlots += Add;

    private static void Add() => Core.Guard("skill setup", () =>
    {
        var tree = ProfessionSkillTree.GetProfessionTree(ProgressionPath.Forging);
        if (tree == null)
        {
            Core.Log.Error("No Forging tree, so the Mjolnir skill isn't added.");
            return;
        }
        var heartcall = FindHeartcall(tree);
        if (heartcall == null)
        {
            Core.Log.Error("Couldn't find Heartcall, so the Mjolnir skill isn't added. Forging slots: "
                + string.Join(", ", tree.Slots.Select(s => $"{s.Name} ({s.Hash})")));
            return;
        }
        if (ProfessionSkill.All.Any(s => s.Hash == SkillHash) || tree.GetSlot(SlotHash, out _) || tree.GetSlot(ThorSlotHash, out _)
            || tree.GetSlot(FlightSlotHash, out _))
        {
            Core.Log.Error($"Skill hash {SkillHash} or slot hash {SlotHash} or {ThorSlotHash} is already taken, so the Mjolnir skill isn't added.");
            return;
        }

        var skill = ScriptableObject.CreateInstance<MjolnirSkill>();
        skill.name = Name;
        skill.hideFlags = HideFlags.DontUnloadUnusedAsset;
        skill.SetHash(SkillHash);
        // The testing area loops over both lists, so neither may be null.
        Static(skill) = new List<PositionedStaticPrefab>();
        Dynamic(skill) = PracticeProps();
        // The practice area's pictures: throw the hammer hard, and it strikes the dummy.
        CustomSkillsAPI.Core.AddProfessionSkill(skill, PracticePictures());
        // Positions on the shrine are (depth, across, up), up from the table: Heartcall is at (0, 0.24, 0), its Ember and
        // Furor Heartcaller up and out to (0.33, 0.24) and (0.51, 0.07), and Power Strike Plus straight up at (0, 0.35).
        // Mjolnir climbs from Heartcall into the space above them all, never below the table (mjolnir tree lists them).
        var glyph = Glyph();
        Slot = CustomSkillsAPI.Core.AddProgressionSlot(skill, WorthyName, Cost, new List<uint> { heartcall.Hash }, SlotHash,
            new Vector3(0f, 0.16f, 0.45f), ProgressionPath.Forging, glyph);
        ThorSlot = CustomSkillsAPI.Core.AddProgressionSlot(skill, ThorName, ThorCost, new List<uint> { SlotHash }, ThorSlotHash,
            new Vector3(0f, 0.32f, 0.55f), ProgressionPath.Forging, glyph);
        FlightSlot = CustomSkillsAPI.Core.AddProgressionSlot(skill, FlightName, FlightCost, new List<uint> { ThorSlotHash }, FlightSlotHash,
            new Vector3(0f, 0.50f, 0.46f), ProgressionPath.Forging, glyph);
        Instance = skill;
        Core.Log.Msg($"Mjolnir added to the Forging tree: {WorthyName} after {heartcall.Name} ({heartcall.Hash}), cost {Cost}, "
            + $"{ThorName} after it, cost {ThorCost}, and {FlightName} beside Thor, cost {FlightCost}.");
    });

    // The orb's glyph, embedded in the mod. Null (the game's fallback) if it won't load.
    private static Texture2D Glyph() => Picture("Runeforged.Glyph.png", "Glyph_Runeforged");

    // The practice area's pictures, in order. Any that won't load are left out.
    private static Sprite[] PracticePictures()
    {
        var sprites = new List<Sprite>();
        for (int i = 1; i <= 2; i++)
        {
            var texture = Picture($"Runeforged.Practice{i}.png", $"Runeforged_Practice{i}");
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
        using var stream = typeof(Skill).Assembly.GetManifestResourceStream(resource);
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
        if (props.Count < 2) Core.Log.Warning($"Found {props.Count} of the 2 practice props for Mjolnir's testing area.");
        return props;
    }

    // Heartcall itself, not its Ember and Furor modifiers.
    private static ProgressionSlot FindHeartcall(ProfessionSkillTree tree)
    {
        foreach (var slot in tree.Slots)
            if (slot.Skill is HeartCall) return slot;
        return null;
    }

    // Owned for real, as opposed to lent while practising the orb.
    public static bool Owns(Player player)
    {
        if (Instance == null || player?.ProgressionManager == null) return false;
        if (!player.ProgressionManager.SkillUnlocked(Instance)) return false;
        return player.ProgressionManager.IsSlotAvailable(Slot) is SkillStatus.Owned or SkillStatus.OwnedLocked
            or SkillStatus.TestingOwned or SkillStatus.TestingLockedOwned;
    }

    // This slot owned (or lent while practising the orb).
    public static bool OwnsSlot(Player player, ProgressionSlot slot) =>
        Instance != null && slot != null && player?.ProgressionManager != null && player.ProgressionManager.SkillUnlocked(Instance)
        && player.ProgressionManager.IsSlotAvailable(slot) is SkillStatus.Owned or SkillStatus.OwnedLocked
            or SkillStatus.TestingOwned or SkillStatus.TestingLockedOwned;

    // 1 with Worthy, 2 with Thor too (practising counts while it lasts).
    public static int Level(Player player) =>
        Instance != null && player?.ProgressionManager != null ? player.ProgressionManager.GetLevel(Instance) : 0;

    // Has it, owned or lent while practising.
    public static bool Has(Player player) =>
        Instance != null && player?.ProgressionManager != null && player.ProgressionManager.SkillUnlocked(Instance);
}
