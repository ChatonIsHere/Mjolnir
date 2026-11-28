using System.Collections.Generic;
using System.Linq;
using Alta.Networking.Scripts.Player;
using UnityEngine;

namespace Mjolnir;

// The Mjolnir skill itself does nothing on unlock: the server checks who owns it when they bind, throw or recall.
public class MjolnirSkill : ProfessionSkill
{
    // Raised so a player practising the orb can buy it (the host's CanOnlyBuySkillsAfterPracticing).
    public void Executed(IPlayer player) => ExecuteSkill(player);

    internal void SetHash(uint value) => hash = (int)value;
}

// Puts the skill in the Forging tree, after Forging Power Strike Plus, through CustomSkillsAPI. Runs on both sides,
// so every client builds the same tree as the server.
internal static class Skill
{
    // Both 1-65535, as CustomSkillsAPI asks, and checked against the game's own at startup.
    public const uint SkillHash = 47151;
    public const uint SlotHash = 47152;
    public const uint Cost = 2;
    public const string Name = "Mjolnir";
    // Mjolnir Plus: a second slot for the same skill, so owning both makes it level 2.
    public const uint PlusSlotHash = 47153;
    public const uint PlusCost = 1;
    public const string PlusName = "Mjolnir Plus";

    public static MjolnirSkill Instance { get; private set; }
    public static ProgressionSlot Slot { get; private set; }
    public static ProgressionSlot PlusSlot { get; private set; }

    public static void Register() => CustomSkillsAPI.Core.SetUpProgressionSlots += Add;

    private static void Add() => Core.Guard("skill setup", () =>
    {
        var tree = ProfessionSkillTree.GetProfessionTree(ProgressionPath.Forging);
        if (tree == null)
        {
            Core.Log.Error("No Forging tree, so the Mjolnir skill isn't added.");
            return;
        }
        var plus = FindPowerStrikePlus(tree);
        if (plus == null)
        {
            Core.Log.Error("Couldn't find Forging Power Strike Plus, so the Mjolnir skill isn't added. Forging slots: "
                + string.Join(", ", tree.Slots.Select(s => $"{s.Name} ({s.Hash})")));
            return;
        }
        if (ProfessionSkill.All.Any(s => s.Hash == SkillHash) || tree.GetSlot(SlotHash, out _) || tree.GetSlot(PlusSlotHash, out _))
        {
            Core.Log.Error($"Skill hash {SkillHash} or slot hash {SlotHash} is already taken, so the Mjolnir skill isn't added.");
            return;
        }

        var skill = ScriptableObject.CreateInstance<MjolnirSkill>();
        skill.name = Name;
        skill.hideFlags = HideFlags.DontUnloadUnusedAsset;
        skill.SetHash(SkillHash);
        CustomSkillsAPI.Core.AddProfessionSkill(skill, plus.Skill.PracticeGlyphSprites);
        Slot = CustomSkillsAPI.Core.AddProgressionSlot(skill, Name, Cost, new List<uint> { plus.Hash }, SlotHash,
            plus.Position + new Vector3(0f, 0.12f, 0f), ProgressionPath.Forging);
        PlusSlot = CustomSkillsAPI.Core.AddProgressionSlot(skill, PlusName, PlusCost, new List<uint> { SlotHash }, PlusSlotHash,
            plus.Position + new Vector3(0f, 0.24f, 0f), ProgressionPath.Forging);
        Instance = skill;
        Core.Log.Msg($"Mjolnir skill added to the Forging tree after {plus.Name} ({plus.Hash}), cost {Cost}, and {PlusName} after it, cost {PlusCost}.");
    });

    // The Plus slot is a Power Strike that depends on another Power Strike slot.
    private static ProgressionSlot FindPowerStrikePlus(ProfessionSkillTree tree)
    {
        ProgressionSlot byName = null, byShape = null;
        foreach (var slot in tree.Slots)
        {
            if (slot.Skill is not PowerStrike) continue;
            if (slot.Name != null && slot.Name.Replace(" ", "").ToLowerInvariant().Contains("powerstrikeplus")) byName = slot;
            foreach (var dep in slot.Dependencies)
                if (tree.GetSlot(dep, out var parent) && parent.Skill is PowerStrike) byShape = slot;
        }
        return byName ?? byShape;
    }

    // Owned for real, as opposed to lent while practising the orb.
    public static bool Owns(Player player)
    {
        if (Instance == null || player?.ProgressionManager == null) return false;
        if (!player.ProgressionManager.SkillUnlocked(Instance)) return false;
        return player.ProgressionManager.IsSlotAvailable(Slot) is SkillStatus.Owned or SkillStatus.OwnedLocked
            or SkillStatus.TestingOwned or SkillStatus.TestingLockedOwned;
    }

    // 1 with Mjolnir, 2 with Mjolnir Plus too (practising counts while it lasts).
    public static int Level(Player player) =>
        Instance != null && player?.ProgressionManager != null ? player.ProgressionManager.GetLevel(Instance) : 0;

    // Has it, owned or lent while practising.
    public static bool Has(Player player) =>
        Instance != null && player?.ProgressionManager != null && player.ProgressionManager.SkillUnlocked(Instance);
}
