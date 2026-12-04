using System.Collections.Generic;
using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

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
    // Empowered (charged by Stormcaller or Storm Edge): a wider cone, more range, a higher distance cap.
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
    // A spear head on a Rod Long: a spear (Gungnir never gives up a lock and always comes back). Flies point first.
    Spear,
    // An axe head on a handle's end (the Axe Head GreatCurve: Stormbreaker's). Whirls.
    Axe,
    // A pickaxe head: mines where it hits.
    Pick,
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
        new HeadType { Prefab = 13816, Name = "Spear Head Standard", Kind = HeadKind.Spear, BonusShare = 1f },
        new HeadType { Prefab = 13554, Name = "Spear Head Pyramid", Kind = HeadKind.Spear, BonusShare = 1f },
        new HeadType { Prefab = 13680, Name = "Spear Head Spiky", Kind = HeadKind.Spear, BonusShare = 1f },
        new HeadType { Prefab = 10056, Name = "Axe Head GreatCurve", Kind = HeadKind.Axe, BonusShare = 0.8f },
        new HeadType { Prefab = 35878, Name = "Pickaxe Head", Kind = HeadKind.Pick, BonusShare = 0.8f },
    };

    // A spear head's shafts (Spears.cs makes it snap onto their end): Rod Long, Rod Medium, Handle Spear. Lightning forging fuses one
    // onto a Rod Long.
    public const uint SpearShaft = 44066;
    public static readonly uint[] SpearShafts = { 44066, 44204, 20640 };

    public static bool IsSpearHead(uint prefab)
    {
        foreach (var head in Heads)
            if (head.Prefab == prefab) return head.Kind == HeadKind.Spear;
        return false;
    }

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
        new HandleType { Prefab = 20640, Name = "Handle Spear", Length = HandleLength.Long, Kind = HandleKind.Wood },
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
                if (head.Kind != HeadKind.Spear || System.Array.IndexOf(SpearShafts, handle.Prefab) >= 0)
                    all.Add(new HammerRecipe
                {
                    Name = $"{head.Name} on {handle.Name}", HandlePrefab = handle.Prefab, HeadPrefab = head.Prefab, Head = head, Handle = handle,
                });
        return all;
    }

    // Axe blades that can sit on a hammer's handle beside its head (an axe-hammer), straight on a side slot or on a
    // Craft Piece Side (Handle Medium Cool and Large Branch have no axe slot of their own). The Axe Head GreatCurve
    // (10056) is made for a handle's end, so it only gets there forged on (Stormbreaker).
    public static readonly uint[] AxeHeads = { 50322, 17400, 9918, 10056 };
    private static readonly uint[] AxeAdapters = { 1274, 24046, 32160 };

    // The recipe this pickup is, or null: a top-level part with one other part on it, the two being a recipe's head
    // and handle (whichever of them the game makes the top); or a handle with a head and an axe blade.
    public static HammerRecipe Match(Pickup pickup) => Match(pickup, out _, out _);

    public static HammerRecipe Match(Pickup pickup, out CraftingPart head, out CraftingPart axe)
    {
        head = axe = null;
        var top = pickup?.CraftingPart;
        if (top == null || top.ConnectedTo != null || top.Entity?.Prefab == null) return null;
        CraftingPart first = null, second = null;
        foreach (var slot in top.Slots)
        {
            var c = slot.ConnectedPart;
            if (c == null) continue;
            if (first == null) first = c;
            else if (second == null) second = c;
            else return null;
        }
        if (first == null || first.Entity?.Prefab == null) return null;
        uint t = top.Entity.Prefab.Hash;
        if (second == null)
        {
            if (HasParts(first)) return null;
            uint f = first.Entity.Prefab.Hash;
            foreach (var recipe in All)
            {
                if (recipe.HandlePrefab == t && recipe.HeadPrefab == f) head = first;
                else if (recipe.HeadPrefab == t && recipe.HandlePrefab == f) head = top;
                else continue;
                return recipe;
            }
            return null;
        }
        // Two parts on the handle: a head, and an axe blade (or a craft piece carrying only one), or a legendary's
        // part forged on beside it (Side).
        foreach (var (h, other) in new[] { (first, second), (second, first) })
        {
            if (h.Entity?.Prefab == null || HasParts(h)) continue;
            var blade = Blade(other);
            if (blade == null && !Side(h.Entity.Prefab.Hash, other)) continue;
            foreach (var recipe in All)
                if (recipe.HandlePrefab == t && recipe.HeadPrefab == h.Entity.Prefab.Hash)
                {
                    head = h;
                    axe = blade;
                    return recipe;
                }
        }
        return null;
    }

    // A part the legendary rite forges on beside a head, which leaves it the same weapon: Stormbreaker's hammer head
    // (on a Craft Piece Side, beside an axe head), Gungnir's guard (beside a spear head).
    private static bool Side(uint head, CraftingPart other)
    {
        var kind = HeadOf(head)?.Kind;
        if (kind == HeadKind.Spear) return other.Entity?.Prefab != null && other.Entity.Prefab.Hash == Guard && !HasParts(other);
        if (kind != HeadKind.Axe) return false;
        var on = other;
        if (on.Entity?.Prefab != null && System.Array.IndexOf(AxeAdapters, on.Entity.Prefab.Hash) >= 0)
        {
            on = null;
            foreach (var slot in other.Slots)
            {
                if (slot.ConnectedPart == null) continue;
                if (on != null) return false;
                on = slot.ConnectedPart;
            }
        }
        return on?.Entity?.Prefab != null && HeadOf(on.Entity.Prefab.Hash)?.Kind is HeadKind.Smith or HeadKind.Nimble or HeadKind.Breaker or HeadKind.Maul
            && !HasParts(on);
    }

    public static HeadType HeadOf(uint prefab)
    {
        foreach (var h in Heads)
            if (h.Prefab == prefab) return h;
        return null;
    }

    // Gungnir's guard, the Guard Pointy Ends (found by name: 0 until the prefabs are loaded).
    private static uint _guard;

    public static uint Guard => _guard != 0 ? _guard : _guard = PrefabNamed("Guard Pointy Ends");

    // Tied from leather strips (by their material): a wrap down the grip rather than a rope tassel.
    public static bool IsLeather(PhysicalMaterial m) =>
        m != null && (m.name.IndexOf("Leather", System.StringComparison.OrdinalIgnoreCase) >= 0
            || m.name.IndexOf("Fabric", System.StringComparison.OrdinalIgnoreCase) >= 0);

    // A prefab's name (as the game lists it, not a spawned copy's), or its hash if it has none.
    public static string PrefabName(uint hash) =>
        Alta.Networking.PrefabManager.GetPrefab(hash)?.Entity is { } e ? e.name : hash.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // A prefab's hash by its name (spaces and case don't matter), or 0.
    public static uint PrefabNamed(string name)
    {
        string want = name.Replace(" ", "");
        foreach (var p in Alta.Networking.PrefabManager.AllPrefabs)
            if (p?.Entity != null && string.Equals(p.Entity.name.Replace(" ", ""), want, System.StringComparison.OrdinalIgnoreCase))
                return p.Hash;
        return 0;
    }

    // The axe blade this part is, or carries as a craft piece's only part.
    private static CraftingPart Blade(CraftingPart part)
    {
        if (part?.Entity?.Prefab == null) return null;
        uint hash = part.Entity.Prefab.Hash;
        if (System.Array.IndexOf(AxeHeads, hash) >= 0) return HasParts(part) ? null : part;
        if (System.Array.IndexOf(AxeAdapters, hash) < 0) return null;
        CraftingPart only = null;
        foreach (var slot in part.Slots)
        {
            if (slot.ConnectedPart == null) continue;
            if (only != null) return null;
            only = slot.ConnectedPart;
        }
        return only?.Entity?.Prefab != null && System.Array.IndexOf(AxeHeads, only.Entity.Prefab.Hash) >= 0 && !HasParts(only) ? only : null;
    }

    // An axe-hammer's blade, or null.
    public static CraftingPart AxeOf(Pickup pickup)
    {
        Match(pickup, out _, out var axe);
        return axe;
    }

    // How close a Rope Clump must come to a handle's end (Pommel) to tie on as a tassel.
    public const float TieMeters = 0.12f;

    // The point of a collider nearest a point (a concave mesh can't say: its bounds do instead), or fallback.
    public static Vector3 Nearest(Collider c, Vector3 to, Vector3 fallback) =>
        c == null ? fallback : c is MeshCollider { convex: false } ? c.bounds.ClosestPoint(to) : c.ClosestPoint(to);

    // A part's own solid colliders, not those of parts joined onto it (a handle's children include the head).
    private static bool Own(Collider c, CraftingPart part) =>
        c != null && c.enabled && c.gameObject.activeInHierarchy && !c.isTrigger && c.GetComponentInParent<CraftingPart>() == part;

    // A part's biggest solid collider of its own: a handle's grip.
    public static Collider Grip(CraftingPart part)
    {
        Collider best = null;
        float size = 0f;
        if (part == null) return null;
        foreach (var c in part.GetComponentsInChildren<Collider>())
        {
            if (!Own(c, part)) continue;
            float s = c.bounds.size.sqrMagnitude;
            if (s > size)
            {
                best = c;
                size = s;
            }
        }
        return best;
    }

    // The middle of a part's own solid colliders (its transform if it has none).
    public static Vector3 Middle(CraftingPart part)
    {
        bool any = false;
        var box = new Bounds();
        foreach (var c in part.GetComponentsInChildren<Collider>())
        {
            if (!Own(c, part)) continue;
            if (any) box.Encapsulate(c.bounds);
            else box = c.bounds;
            any = true;
        }
        return any ? box.center : part.transform.position;
    }

    // The end of the handle away from the head, where a tassel ties on: along the handle from its grip, the last of
    // its own colliders.
    public static Vector3 Pommel(CraftingPart head, CraftingPart handle, Collider grip)
    {
        var mid = grip.bounds.center;
        var away = handle.LengthAxis.sqrMagnitude > 0.0001f ? handle.LengthAxis.normalized : (mid - Middle(head)).normalized;
        if (Vector3.Dot(Middle(head) - mid, away) > 0f) away = -away;
        var far = mid + away * 3f;
        var end = Nearest(grip, far, mid);
        float best = (end - far).sqrMagnitude;
        foreach (var c in handle.GetComponentsInChildren<Collider>())
        {
            if (c == grip || !Own(c, handle)) continue;
            var p = Nearest(c, far, mid);
            float d = (p - far).sqrMagnitude;
            if (d < best)
            {
                best = d;
                end = p;
            }
        }
        return end;
    }

    // The head and handle of a matched hammer, whichever is the top part.
    public static bool Parts(Pickup pickup, HammerRecipe recipe, out CraftingPart head, out CraftingPart handle)
    {
        head = handle = null;
        var top = pickup?.CraftingPart;
        if (top == null || recipe == null || top.Entity?.Prefab == null) return false;
        bool topIsHead = top.Entity.Prefab.Hash == recipe.HeadPrefab;
        foreach (var slot in top.Slots)
        {
            var c = slot.ConnectedPart;
            if (c?.Entity?.Prefab == null) continue;
            if (topIsHead) handle = c;
            else if (c.Entity.Prefab.Hash == recipe.HeadPrefab) head = c;
        }
        if (topIsHead) head = top;
        else handle = top;
        return head != null && handle != null;
    }

    // The Training Hammer from the practice area: thrown while practising, it flies like a bound one.
    public static bool IsPracticeHammer(Pickup pickup) => pickup?.Entity?.Prefab != null && pickup.Entity.Prefab.Hash == Skills.TrainingHammer;

    // A magic item's kind, as its record keeps it: a recipe's name, a sword's (SwordKind and its blade) or a bow's
    // (BowKind and the bow).
    public const string SwordKind = "Sword: ", BowKind = "Bow: ";

    // The game's bows: Bow (wood, a whole item) and Metal Bow (takes Bow Blades on Craft Piece Sides).
    public const uint WoodBow = 56546, MetalBow = 25100, BowBlade = 27416;

    public static bool IsBow(uint prefab) => prefab is WoodBow or MetalBow;

    public static string KindOf(Pickup pickup)
    {
        if (Match(pickup) is { } recipe) return recipe.Name;
        var top = pickup?.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
        if (top?.Entity?.Prefab != null && IsBow(top.Entity.Prefab.Hash)) return BowKind + PrefabName(top.Entity.Prefab.Hash);
        return top != null && HofundSword.AnyBladeOf(top) is { } blade ? SwordKind + PrefabName(blade.Entity.Prefab.Hash) : null;
    }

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
