using System;
using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// A bound hammer's weight (item weight times material weight, as arrows use) sets its speed and knockback; the
// game's own metal damage still applies. The head's metal also sets how fast Thor's charge builds.
internal static class Metals
{
    private static readonly Dictionary<string, float> Charge = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Copper"] = 1.5f,
        ["Silver"] = 1.4f,
        ["Gold"] = 1.35f,
        ["White Gold Alloy"] = 1.25f,
        ["Aluminium"] = 1.2f,
        ["Tin"] = 1.2f,
        ["Brass"] = 1.15f,
        ["Orchi Alloy"] = 1.1f,
    };

    // The true Mjolnir's handle (with a mythril Hammer Head and a tassel). Bound, its handle turns mythril too.
    public const uint MjolnirHandle = 19180;
    private static readonly HashSet<string> MetalNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Iron", "Copper", "Silver", "Gold", "Mythril", "Tin", "Brass", "Aluminium", "White Gold Alloy", "Orchi Alloy",
        "Darksteel Alloy", "Evinon Steel Alloy", "Red Iron Alloy",
    };

    public static bool IsMetal(string material) => material != null && MetalNames.Contains(material);

    public static void Apply(Bound b)
    {
        b.Solids = null;
        Recipes.Parts(b.Pickup, b.Recipe, out var head, out var handle);
        var headMetal = head?.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial;
        var handlePart = handle?.GetComponent<PhysicalMaterialPart>();
        // A mythril Hammer Head on a Handle Medium Straight: binding makes the whole hammer mythril.
        if (b.Recipe.Head.Prefab == 43146 && b.Recipe.Handle.Prefab == MjolnirHandle && handlePart != null
            && string.Equals(headMetal?.name, "Mythril", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(handlePart.PhysicalMaterial?.name, "Mythril", StringComparison.OrdinalIgnoreCase))
            handlePart.SetMaterial(headMetal);
        b.Weight = b.Pickup.TotalWeight;
        float speed = SpeedFor(b.Weight), turn = Mathf.Pow(speed, 1.4f);
        b.Flight = b.Recipe.Flight.Weighed(speed, turn);
        // A metal handle (by kind, or a handle made of metal) conducts Thor's charge faster.
        bool metalHandle = b.Recipe.Handle.Kind == HandleKind.Metal || (handlePart?.PhysicalMaterial != null && MetalNames.Contains(handlePart.PhysicalMaterial.name));
        b.ChargeRate = metalHandle ? 1.25f : 1f;
        b.Metal = "";
        if (headMetal != null)
        {
            b.Metal = headMetal.name;
            if (Charge.TryGetValue(headMetal.name, out float c)) b.ChargeRate *= c;
        }
        b.Axe = Recipes.AxeOf(b.Pickup);
        b.AxeMetal = b.Axe?.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial?.name ?? "";
        b.Stormbreaker = IsStormbreaker(b);
        if (Config.Debug && b.Axe != null) Core.Log.Msg($"{b.OwnerName}'s hammer has a {b.AxeMetal} {b.Axe.Entity?.name} blade{(b.Stormbreaker ? ": it's Stormbreaker" : "")}.");
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer: {b.Metal} {b.Recipe.Name}, weight {b.Weight:F2}; flies x{speed:F2}, turns x{turn:F2}, "
            + $"knocks back {Knockback.Meters(b):F1} m; Thor charges x{b.ChargeRate:F2}.");
    }

    // Stormbreaker: a mythril Metal Hammer Head on a Rod Long and a mythril Axe Head GreatCurve beside it (forged on, on
    // a Craft Piece Side: Forge.cs).
    public static bool IsStormbreaker(Bound b) => IsStormbreaker(b.Recipe, b.Metal, b.Axe, b.AxeMetal);

    private static bool IsStormbreaker(HammerRecipe recipe, string metal, Alta.Crafting.CraftingPart axe, string axeMetal) =>
        axe?.Entity?.Prefab != null && axe.Entity.Prefab.Hash == 10056 && recipe.Handle.Prefab == 44066 && recipe.Head.Prefab == 22876
        && string.Equals(metal, "Mythril", StringComparison.OrdinalIgnoreCase)
        && string.Equals(axeMetal, "Mythril", StringComparison.OrdinalIgnoreCase);

    // What an unattuned weapon is, as far as where it's attuned goes, from how it's made: Gungnir (a spear head),
    // Stormbreaker, or else a hammer (the true Mjolnir needs its tassel, tied on only once it's attuned).
    public static Definition DefOf(Pickup pickup, HammerRecipe recipe)
    {
        if (recipe.Head.Kind == HeadKind.Spear) return Weapons.Gungnir;
        Recipes.Match(pickup, out var head, out var axe);
        string metal = head?.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial?.name ?? "";
        string axeMetal = axe?.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial?.name ?? "";
        return IsStormbreaker(recipe, metal, axe, axeMetal) ? Weapons.Stormbreaker : Weapons.Hammer;
    }

    // Like a bow's arrow: the standard weight flies at the configured speeds, heavier slower, lighter faster.
    public static float SpeedFor(float weight) =>
        weight <= 0f ? 1f : Mathf.Clamp(Mathf.Pow(Config.WeightReference / weight, Config.WeightSpeedExponent), Config.WeightSpeedMin, Config.WeightSpeedMax);
}
