using System;
using System.Collections.Generic;
using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// Hofund itself: a gold great sword blade (Great Sword Blade, Thick Great Sword Blade or Large Longsword Blade) anywhere in
// the held item, whatever guard and handle it's on. Shared: the server checks it, the client aims it from the bridge.
internal static class HofundSword
{
    private static readonly uint[] Blades = { 63886, 25802, 56124 };
    private static readonly List<CraftingPart> Parts = new();

    public static bool IsBlade(uint prefab) => Array.IndexOf(Blades, prefab) >= 0;

    // A great sword blade of any metal in this item, or null: what makes it a sword that can be enchanted.
    public static CraftingPart AnyBladeOf(Pickup top)
    {
        Parts.Clear();
        top.GetComponentsInChildren(Parts);
        CraftingPart found = null;
        foreach (var part in Parts)
            if (part.Entity?.Prefab != null && IsBlade(part.Entity.Prefab.Hash)) found = part;
        Parts.Clear();
        return found;
    }

    // Hofund's blade in this item (a handle's children include what's joined on), or null.
    public static CraftingPart BladeOf(Pickup top)
    {
        Parts.Clear();
        top.GetComponentsInChildren(Parts);
        CraftingPart found = null;
        foreach (var part in Parts)
        {
            var prefab = part.Entity?.Prefab;
            if (prefab == null || Array.IndexOf(Blades, prefab.Hash) < 0) continue;
            if (string.Equals(part.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial?.name, "Gold", StringComparison.OrdinalIgnoreCase))
                found = part;
        }
        Parts.Clear();
        return found;
    }

    // What this hand holds, as a whole item.
    public static Pickup Held(Controller hand)
    {
        var p = hand?.Interactor?.InteractingWith as Pickup;
        return p == null ? null : p.CraftingPart?.GetTopLevel()?.Pickup ?? p;
    }

    // The middle of the blade.
    public static Vector3 Middle(CraftingPart blade) => Recipes.Grip(blade)?.bounds.center ?? blade.transform.position;

    // The way the sword points: from the item's origin (its handle) to the middle of the blade. Measured on the sword
    // alone, so it holds however the hand grips it and while a held item lags the hand.
    public static Vector3 Pointing(Pickup top, CraftingPart blade) => (Middle(blade) - top.transform.position).normalized;
}
