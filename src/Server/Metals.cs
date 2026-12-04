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
        var headMetal = Holder(head)?.PhysicalMaterial;
        var handlePart = Holder(handle);
        b.Weight = b.Pickup.TotalWeight;
        float speed = SpeedFor(b.Weight), turn = Mathf.Pow(speed, 1.4f);
        b.Flight = b.Recipe.Flight.Weighed(speed, turn);
        // A legendary's rank: faster throws and recalls.
        int rank = b.Rank;
        if (rank > 0)
        {
            b.Flight.SpeedScale *= Legends.Speed(rank);
            b.Flight.MinFlightSpeed *= Legends.Speed(rank);
            b.Flight.ReturnSpeed *= Legends.Recall(rank);
        }
        // A metal handle (by kind, or a handle made of metal) conducts Thor's charge faster.
        bool metalHandle = b.Recipe.Handle.Kind == HandleKind.Metal || (handlePart?.PhysicalMaterial != null && MetalNames.Contains(handlePart.PhysicalMaterial.name));
        b.ChargeRate = metalHandle ? 1.25f : 1f;
        b.Metal = "";
        if (headMetal != null)
        {
            b.Metal = headMetal.name;
            if (Charge.TryGetValue(headMetal.name, out float c)) b.ChargeRate *= c;
        }
        // An axe's blade is its head; an axe-hammer's is beside it.
        b.Axe = b.Recipe.Head.Kind == HeadKind.Axe ? head : Recipes.AxeOf(b.Pickup);
        b.AxeMetal = Of(b.Axe);
        if (Config.Debug && b.Axe != null) Core.Log.Msg($"{b.OwnerName}'s hammer has a {b.AxeMetal} {b.Axe.Entity?.name} blade{(b.Stormbreaker ? ": it's Stormbreaker" : "")}.");
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer: {b.Metal} {b.Recipe.Name}, weight {b.Weight:F2}; flies x{speed:F2}, turns x{turn:F2}, "
            + $"knocks back {Knockback.Meters(b):F1} m; Thor charges x{b.ChargeRate:F2}.");
    }

    // What a weapon is: the legendary its record says, or else its class's enchanted weapon (a spear head makes a
    // spear).
    public static Definition DefOf(Fingerprint print, HammerRecipe recipe) =>
        print is { Legend.Length: > 0 } && Weapons.Find(print.Legend) is { } legend ? legend
        : recipe == null && print is { IsSword: true } ? Weapons.Sword
        : recipe == null && print is { IsBow: true } ? Weapons.Bow
        : recipe?.Head.Kind switch { HeadKind.Spear => Weapons.Spear, HeadKind.Axe => Weapons.Axe, HeadKind.Pick => Weapons.Pick, _ => Weapons.Hammer };

    public static Definition DefOf(Pickup pickup, HammerRecipe recipe) => DefOf(Store.Of(pickup), recipe);

    // A part's metal (its physical material's name), or "".
    public static string Of(Alta.Crafting.CraftingPart part) => Holder(part)?.PhysicalMaterial?.name ?? "";

    // The part's own material holder: on the part, or on a child of it that isn't another part (some prefabs keep it
    // on their model). Null if the part has none (wooden parts).
    public static PhysicalMaterialPart Holder(Alta.Crafting.CraftingPart part)
    {
        if (part == null) return null;
        var own = part.GetComponent<PhysicalMaterialPart>();
        if (own != null) return own;
        foreach (var h in part.GetComponentsInChildren<PhysicalMaterialPart>(true))
            if (h.GetComponentInParent<Alta.Crafting.CraftingPart>() == part) return h;
        return null;
    }

    public static bool Is(Alta.Crafting.CraftingPart part, string metal) => string.Equals(Of(part), metal, StringComparison.OrdinalIgnoreCase);

    // Turns a part to this metal (by the material's name). False if there's no such material.
    public static bool Set(Alta.Crafting.CraftingPart part, string metal)
    {
        var holder = Holder(part);
        if (holder == null) return false;
        foreach (var m in Resources.FindObjectsOfTypeAll<PhysicalMaterial>())
            if (m != null && string.Equals(m.name, metal, StringComparison.OrdinalIgnoreCase))
            {
                holder.SetMaterial(m);
                return true;
            }
        return false;
    }

    // Like a bow's arrow: the standard weight flies at the configured speeds, heavier slower, lighter faster.
    public static float SpeedFor(float weight) =>
        weight <= 0f ? 1f : Mathf.Clamp(Mathf.Pow(Config.WeightReference / weight, Config.WeightSpeedExponent), Config.WeightSpeedMin, Config.WeightSpeedMax);
}
