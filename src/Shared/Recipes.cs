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
    // The hammer's speed for its weight, against a standard iron Hammer Head on a Rod Medium (throws and dashes use it).
    public float SpeedScale = 1f;

    // This profile for one hammer of this build: heavier flies and turns slower, lighter faster.
    public FlightProfile Weighed(float speed, float turn)
    {
        var f = (FlightProfile)MemberwiseClone();
        f.SpeedScale = speed;
        f.MinFlightSpeed *= speed;
        f.ReturnSpeed *= speed;
        f.SteerAcceleration *= turn;
        return f;
    }

    public float Cone(bool empowered) => empowered ? EmpoweredConeDegrees : HomingConeDegrees;
    public float Vertical(bool empowered) => empowered ? EmpoweredVerticalDegrees : HomingVerticalDegrees;
    public float Range(bool empowered) => empowered ? EmpoweredRangeMeters : HomingRangeMeters;
    public float DamageMax(bool empowered) => empowered ? EmpoweredDamageMaxMultiplier : DamageMaxMultiplier;
}

// What a hammer does after it hits something alive in flight.
internal enum HeadKind
{
    // Hammer Head Small: quick, light, ricochets to the next target (twice, at 85% each time).
    Nimble,
    // Hammer Head: the standard; springs back to the thrower's empty hand.
    Smith,
    // Metal Hammer Head: goes through (twice, at 80% each time).
    Breaker,
    // WarHammer: slow and heavy, spins end over end and hits everything it passes.
    Maul,
}

internal sealed class HeadType
{
    public uint Prefab;
    public string Name;
    public HeadKind Kind;
    // How much of the distance bonus it gets (heavy heads hit hard already).
    public float BonusShare;
}

internal enum HandleLength { Short, Medium, Long }

// What the handle is made of: rough wood tumbles, metal conducts Thor's lightning, Hebios wood reaches further.
internal enum HandleKind { Rough, Wood, Metal, Hebios }

internal sealed class HandleType
{
    public uint Prefab;
    public string Name;
    public HandleLength Length;
    public HandleKind Kind;
    // The Tonfa: comes back to the thrower on its own after a hit, a wall, or the end of its flight.
    public bool Boomerang;
}

// A head and handle that can be bound.
internal sealed class HammerRecipe
{
    public string Name;
    public uint HandlePrefab;
    public uint HeadPrefab;
    public HeadType Head;
    public HandleType Handle;
    public FlightProfile Flight = new();
}

internal static class Recipes
{
    // The game's hammer heads (from `mjolnir hammerparts Hammer`), and the handles with a slot that takes them.
    public static readonly HeadType[] Heads =
    {
        new HeadType { Prefab = 43146, Name = "Hammer Head", Kind = HeadKind.Smith, BonusShare = 1f },
        new HeadType { Prefab = 15476, Name = "Hammer Head Small", Kind = HeadKind.Nimble, BonusShare = 1f },
        new HeadType { Prefab = 22876, Name = "Metal Hammer Head", Kind = HeadKind.Breaker, BonusShare = 0.8f },
        new HeadType { Prefab = 9630, Name = "WarHammer", Kind = HeadKind.Maul, BonusShare = 0.3f },
    };

    public static readonly HandleType[] Handles =
    {
        new HandleType { Prefab = 44204, Name = "Rod Medium", Length = HandleLength.Medium, Kind = HandleKind.Wood },
        new HandleType { Prefab = 59588, Name = "Rod Slim 40cm", Length = HandleLength.Short, Kind = HandleKind.Wood },
        new HandleType { Prefab = 44066, Name = "Rod Long", Length = HandleLength.Long, Kind = HandleKind.Wood },
        new HandleType { Prefab = 57838, Name = "Handle Tonfa", Length = HandleLength.Short, Kind = HandleKind.Wood, Boomerang = true },
        new HandleType { Prefab = 19180, Name = "Handle Medium Straight", Length = HandleLength.Medium, Kind = HandleKind.Wood },
        new HandleType { Prefab = 20300, Name = "Handle Long Straight", Length = HandleLength.Long, Kind = HandleKind.Wood },
        new HandleType { Prefab = 61856, Name = "Handle Medium Cool", Length = HandleLength.Medium, Kind = HandleKind.Metal },
        new HandleType { Prefab = 25290, Name = "Handle Large Cool", Length = HandleLength.Long, Kind = HandleKind.Metal },
        new HandleType { Prefab = 61098, Name = "Handle Large Branch", Length = HandleLength.Long, Kind = HandleKind.Rough },
        new HandleType { Prefab = 24220, Name = "Hebios Handle Naginata", Length = HandleLength.Long, Kind = HandleKind.Hebios },
    };

    // Every head on every handle. The first is Hammer Head on Rod Medium (the practice stand-in, and the old name,
    // so saved bindings still match).
    public static readonly List<HammerRecipe> All = Build();

    private static List<HammerRecipe> Build()
    {
        var all = new List<HammerRecipe>();
        foreach (var head in Heads)
            foreach (var handle in Handles)
                all.Add(new HammerRecipe
                {
                    Name = $"{head.Name} on {handle.Name}", HandlePrefab = handle.Prefab, HeadPrefab = head.Prefab, Head = head, Handle = handle,
                });
        return all;
    }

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
