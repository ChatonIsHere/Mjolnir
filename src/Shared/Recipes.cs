using System.Collections.Generic;
using Alta.Crafting;

namespace Mjolnir;

// How a bound hammer of one build flies and hits. Each recipe can have its own.
internal sealed class FlightProfile
{
    public float FreeFlightSeconds = 10f;
    public float HomingRangeMeters = 30f;
    public float HomingConeDegrees = 8f;
    public float HomingVerticalDegrees = 20f;
    public float SteerAcceleration = 40f;
    public float MinFlightSpeed = 10f;
    public float ReturnSpeed = 20f;
    public float DamageStartMeters = 5f;
    public float DamageFullMeters = 25f;
    public float DamageMaxMultiplier = 2.25f;
    public float EffectivenessFloor = 0.6f;
    // Empowered by Heartcall: a wider cone, more range, a higher distance cap, for a while.
    public float EmpoweredConeDegrees = 14f;
    public float EmpoweredVerticalDegrees = 25f;
    public float EmpoweredRangeMeters = 40f;
    public float EmpoweredDamageMaxMultiplier = 2.6f;

    public float Cone(bool empowered) => empowered ? EmpoweredConeDegrees : HomingConeDegrees;
    public float Vertical(bool empowered) => empowered ? EmpoweredVerticalDegrees : HomingVerticalDegrees;
    public float Range(bool empowered) => empowered ? EmpoweredRangeMeters : HomingRangeMeters;
    public float DamageMax(bool empowered) => empowered ? EmpoweredDamageMaxMultiplier : DamageMaxMultiplier;
}

// A head and handle that can be bound. Add an entry to make another build bindable.
internal sealed class HammerRecipe
{
    public string Name;
    public uint HandlePrefab;
    public uint HeadPrefab;
    public FlightProfile Flight = new();
}

internal static class Recipes
{
    public static readonly List<HammerRecipe> All = new()
    {
        new HammerRecipe { Name = "Hammer Head on Rod Medium", HandlePrefab = 44204, HeadPrefab = 43146 },
    };

    // The recipe this pickup is, or null: a top-level part with exactly one other part on it, the two being a
    // recipe's head and handle (whichever of them the game makes the top).
    public static HammerRecipe Match(Pickup pickup)
    {
        var top = pickup?.CraftingPart;
        if (top == null || top.ConnectedTo != null || top.Entity?.Prefab == null) return null;
        CraftingPart child = null;
        foreach (var slot in top.Slots)
        {
            if (slot.ConnectedPart == null) continue;
            if (child != null) return null;
            child = slot.ConnectedPart;
        }
        if (child == null || child.Entity?.Prefab == null || HasParts(child)) return null;
        uint a = top.Entity.Prefab.Hash, b = child.Entity.Prefab.Hash;
        foreach (var recipe in All)
            if ((recipe.HandlePrefab == a && recipe.HeadPrefab == b) || (recipe.HeadPrefab == a && recipe.HandlePrefab == b))
                return recipe;
        return null;
    }

    // The head and handle of a matched hammer, whichever is the top part.
    public static bool Parts(Pickup pickup, HammerRecipe recipe, out CraftingPart head, out CraftingPart handle)
    {
        head = handle = null;
        var top = pickup?.CraftingPart;
        if (top == null || recipe == null) return false;
        CraftingPart child = null;
        foreach (var slot in top.Slots)
            if (slot.ConnectedPart != null) child = slot.ConnectedPart;
        if (child == null) return false;
        bool topIsHead = top.Entity.Prefab.Hash == recipe.HeadPrefab;
        head = topIsHead ? top : child;
        handle = topIsHead ? child : top;
        return true;
    }

    // The Training Hammer from the practice area: thrown while practising, it flies like a bound one.
    public static bool IsPracticeHammer(Pickup pickup) => pickup?.Entity?.Prefab != null && pickup.Entity.Prefab.Hash == Skill.TrainingHammer;

    // Prefabs that can be the top part of some recipe, for a quick check before Match.
    public static bool CouldBeTop(uint prefab)
    {
        foreach (var r in All)
            if (r.HandlePrefab == prefab || r.HeadPrefab == prefab) return true;
        return false;
    }

    private static bool HasParts(CraftingPart part)
    {
        foreach (var slot in part.Slots)
            if (slot.ConnectedPart != null) return true;
        return false;
    }
}
