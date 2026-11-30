using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mjolnir;

// A bound hammer's metals and weight, read once when it's bound.
// - Weight: the game's own (each part's item weight times its metal's weight multiplier, as arrows use), so Evinon
//   Steel (x3) is heavy and slow and Mythril (x0.75) light and quick, while the game's metal damage (Evinon and
//   Darksteel x3, Mythril x2.5, Silver x2, Copper x0.7) still applies to every hit. It sets speed and knockback.
// - The head's metal also sets how fast Thor's charge builds (the conductors). By name: the game's conductivity is 0
//   for nearly every metal. Anything else charges as iron.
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

    public static void Apply(Bound b)
    {
        b.Weight = b.Pickup.TotalWeight;
        float speed = SpeedFor(b.Weight), turn = Mathf.Pow(speed, 1.4f);
        b.Flight = b.Recipe.Flight.Weighed(speed, turn);
        b.ChargeRate = b.Recipe.Handle.Kind == HandleKind.Metal ? 1.25f : 1f;
        b.Metal = "";
        if (Recipes.Parts(b.Pickup, b.Recipe, out var head, out _) && head.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial is { } metal)
        {
            b.Metal = metal.name;
            if (Charge.TryGetValue(metal.name, out float c)) b.ChargeRate *= c;
        }
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer: {b.Metal} {b.Recipe.Name}, weight {b.Weight:F2}; flies x{speed:F2}, turns x{turn:F2}, "
            + $"knocks back {Knockback.Meters(b):F1} m; Thor charges x{b.ChargeRate:F2}.");
    }

    // Like a bow's arrow: the standard weight flies at the configured speeds, heavier slower, lighter faster.
    public static float SpeedFor(float weight) =>
        weight <= 0f ? 1f : Mathf.Clamp(Mathf.Pow(Config.WeightReference / weight, Config.WeightSpeedExponent), Config.WeightSpeedMin, Config.WeightSpeedMax);
}
