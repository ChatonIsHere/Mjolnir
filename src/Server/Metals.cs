using System;
using System.Collections.Generic;

namespace Mjolnir;

// The head's metal, read once when a hammer is bound, gives it two small traits beside the damage the game already
// gives each metal (copper x0.7, iron x1, silver x2, mythril x2.5, darksteel x3): how fast Thor's charge builds (the
// conductors) and how fast it flies and comes back (light or heavy). By name: the game's own conductivity is 0 for
// nearly every metal and most alloys share one density, so its numbers can't tell them apart. Anything else is iron.
internal static class Metals
{
    private static readonly Dictionary<string, (float Charge, float Speed)> Traits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Copper"] = (1.5f, 1f),
        ["Silver"] = (1.4f, 1f),
        ["Gold"] = (1.35f, 0.9f),
        ["White Gold Alloy"] = (1.25f, 0.95f),
        ["Aluminium"] = (1.2f, 1.15f),
        ["Tin"] = (1.2f, 1f),
        ["Brass"] = (1.15f, 1f),
        ["Mythril"] = (1f, 1.1f),
        ["Orchi Alloy"] = (1.1f, 1.05f),
        ["Darksteel Alloy"] = (1f, 0.95f),
        ["Evinon Steel Alloy"] = (1f, 0.95f),
    };

    public static void Apply(Bound b)
    {
        b.ChargeRate = b.Recipe.Handle.Kind == HandleKind.Metal ? 1.25f : 1f;
        b.Speed = 1f;
        b.Metal = "";
        if (!Recipes.Parts(b.Pickup, b.Recipe, out var head, out _)) return;
        var metal = head.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial;
        if (metal == null) return;
        b.Metal = metal.name;
        if (Traits.TryGetValue(metal.name, out var t))
        {
            b.ChargeRate *= t.Charge;
            b.Speed = t.Speed;
        }
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer: {metal.name} {b.Recipe.Name}; Thor charges x{b.ChargeRate:F2}, flies x{b.Speed:F2}.");
    }
}
