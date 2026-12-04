using System.Collections.Generic;
using System.Globalization;
using Alta.Crafting;
using Alta.Networking;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Magic items here, from the server's Magic messages: their runes cut into the main metal part (a hammer's or axe's
// head, a spear head, a sword's blade), lit while the owner can use what each stands for, with a legendary's rank
// bands at the hand end. A guard carries the first rune on each side, and Stormbreaker's side hammer head its last two. Runes flare when what they stand for fires. Hofund's blade shimmers with the Bifrost's
// colours, and a rank III legendary sparks in a storm. Drawn as children of the item, so they go with it.
internal static class MagicView
{
    private const float ForgetSeconds = 25f;
    private static readonly Color Lit = new(0.55f, 0.8f, 1f, 1f);
    private static readonly Color Flash = new(0.85f, 0.95f, 1f, 1f);
    private static readonly Color Ember = new(1f, 0.6f, 0.25f, 1f);
    private static readonly Color Rime = new(0.75f, 0.9f, 1f, 1f);
    private const float LitLevel = 0.7f, FaintLevel = 0.2f;

    private sealed class Seen
    {
        public string Shape;
        public string Legend = "";
        public int Rank;
        public int[] Runes = new int[0];
        public uint Glow;
        public bool Storm;
        public float At, Charge;
        public Transform Part;
        public RuneRow Row;
        // Rows on the other metal parts, each with which of Runes its marks are.
        public readonly List<(RuneRow Row, int[] Of)> Extra = new();
        public ItemAura Shimmer, Sparks;
        public bool Failed;
    }

    private static readonly Dictionary<uint, Seen> Known = new();
    private static readonly List<uint> Gone = new();
    private static float _nextLook;

    public static void Set(uint entity, bool on, string text)
    {
        if (!on)
        {
            if (Known.TryGetValue(entity, out var old)) Undraw(old);
            Known.Remove(entity);
            return;
        }
        var f = (text ?? "").Split(';');
        if (f.Length != 5) return;
        bool seen = Known.TryGetValue(entity, out var s);
        if (!seen) Known[entity] = s = new Seen();
        s.At = Time.time;
        string shape = f[0] + ";" + f[1] + ";" + f[2];
        uint.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint glow);
        bool storm = f[4] == "1";
        if (shape != s.Shape)
        {
            Undraw(s);
            s.Shape = shape;
            s.Legend = f[0];
            int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Rank);
            var runes = new List<int>();
            foreach (var r in f[2].Split(','))
                if (int.TryParse(r, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) runes.Add(n);
            s.Runes = runes.ToArray();
            s.Glow = glow;
            s.Storm = storm;
            Core.Log.Msg($"Magic item {entity} here: {(s.Legend.Length > 0 ? $"{s.Legend} rank {s.Rank}" : "enchanted")}, {s.Runes.Length} rune(s).");
            Draw(s, entity);
            return;
        }
        if (glow == s.Glow && storm == s.Storm) return;
        s.Glow = glow;
        s.Storm = storm;
        Light(s);
    }

    // A charge of lightning (0-1) on the item: its Thurisaz brightens with it.
    public static void Charge(uint entity, float level)
    {
        if (!Known.TryGetValue(entity, out var s)) return;
        s.Charge = level;
        Light(s);
    }

    // What a rune stands for just fired on this item.
    public static void Flare(uint entity, int rune)
    {
        if (!Known.TryGetValue(entity, out var s) || s.Row == null) return;
        int i = System.Array.IndexOf(s.Runes, rune);
        if (i < 0) return;
        s.Row.Flare(i, Flash);
        foreach (var (row, of) in s.Extra)
        {
            int j = System.Array.IndexOf(of, i);
            if (j >= 0) row.Flare(j, Flash);
        }
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _nextLook || Known.Count == 0) return;
        _nextLook = now + 1f;
        Gone.Clear();
        foreach (var pair in Known)
        {
            if (now - pair.Value.At > ForgetSeconds) Gone.Add(pair.Key);
            else Draw(pair.Value, pair.Key);
        }
        foreach (var id in Gone)
        {
            Undraw(Known[id]);
            Known.Remove(id);
        }
        Gone.Clear();
    }

    public static void Clear()
    {
        foreach (var s in Known.Values) Undraw(s);
        Known.Clear();
    }

    // The runes, if the item is here and they aren't on it yet (or it was unloaded and has come back, or rebuilt).
    private static void Draw(Seen s, uint entity)
    {
        if (Application.isBatchMode || s.Runes.Length == 0) return;
        if (s.Row != null && s.Part != null) return;
        var pickup = NetworkSceneManager.Current?.GetEntity(entity)?.CommonPickup;
        if (pickup == null || !MainPart(pickup, out var part, out var toHand)) return;
        Undraw(s);
        s.Part = part;
        // The true Mjolnir's knot has the head's cheeks: its runes go round the sides.
        Core.Guard("rune marks", () => s.Row = Decals.Runes(part, s.Runes, toHand, s.Rank, otherFaces: s.Legend == "mjolnir"));
        if (s.Row == null)
        {
            if (!s.Failed) Core.Log.Msg($"No runes on {entity}: no mesh found on {part.name}.");
            s.Failed = true;
            return;
        }
        Core.Guard("rune marks on other parts", () => DrawExtra(s, pickup, part, toHand));
        // Hofund's Bifrost colours, Ullr's rime, Brokkr's forge glow.
        if (s.Legend == "hofund") s.Shimmer = ItemAuras.Shimmer(part, Color.white, rainbow: true);
        else if (s.Legend == "ullr") s.Shimmer = ItemAuras.Shimmer(part, Rime);
        else if (s.Legend == "brokkr") s.Shimmer = ItemAuras.Shimmer(part, Ember);
        Light(s);
    }

    // The other metal parts: a guard takes the first rune, a Metal Hammer Head forged on the side (Stormbreaker) the
    // last two.
    private const uint SideHead = 22876;

    private static void DrawExtra(Seen s, Pickup pickup, Transform main, Vector3 toHand)
    {
        var top = pickup.CraftingPart?.GetTopLevel();
        if (top == null) return;
        foreach (var part in top.GetComponentsInChildren<CraftingPart>())
        {
            if (part == null || part.transform == main || part.Entity?.Prefab == null) continue;
            uint hash = part.Entity.Prefab.Hash;
            int[] of = hash == SideHead && s.Runes.Length >= 2 ? new[] { s.Runes.Length - 2, s.Runes.Length - 1 }
                : part.name.IndexOf("Guard", System.StringComparison.OrdinalIgnoreCase) >= 0 ? new[] { 0 }
                : null;
            if (of == null) continue;
            var runes = new int[of.Length];
            for (int i = 0; i < of.Length; i++) runes[i] = s.Runes[of[i]];
            var row = Decals.Runes(part.transform, runes, toHand, fill: 0.6f, ownOnly: true);
            if (row != null) s.Extra.Add((row, of));
            else Core.Log.Msg($"No runes on {part.name}: no mesh of its own.");
        }
    }

    // A hammer's, axe's, spear's or pick's head, a sword's blade or a bow, and the way to the hand from it.
    private static bool MainPart(Pickup pickup, out Transform part, out Vector3 toHand)
    {
        toHand = Vector3.zero;
        part = null;
        if (Recipes.Match(pickup) is { } recipe)
        {
            if (!Recipes.Parts(pickup, recipe, out var head, out var handle)) return false;
            part = head.transform;
            toHand = (Recipes.Middle(handle) - Recipes.Middle(head)).normalized;
            return true;
        }
        var top = pickup.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
        if (top.Entity?.Prefab != null && Recipes.IsBow(top.Entity.Prefab.Hash))
        {
            // Along the bow's limb.
            part = top.transform;
            toHand = -top.transform.up;
            return true;
        }
        var blade = HofundSword.AnyBladeOf(top);
        if (blade == null || top.CraftingPart == null) return false;
        part = blade.transform;
        toHand = (Recipes.Middle(top.CraftingPart) - Recipes.Middle(blade)).normalized;
        return true;
    }

    // Lit runes glow; at rank III every rune and band glows faintly all the time. Thurisaz brightens with a charge.
    private static void Light(Seen s)
    {
        if (s.Row == null) return;
        bool faint = s.Rank >= 3;
        for (int i = 0; i < s.Runes.Length; i++)
        {
            bool lit = (s.Glow & (1u << i)) != 0;
            float level = lit ? LitLevel : faint ? FaintLevel : 0f;
            if (s.Runes[i] == Futhark.Thurisaz && s.Charge > 0f) level = Mathf.Max(level, s.Charge);
            s.Row.Glow(i, Lit, level);
            foreach (var (row, of) in s.Extra)
            {
                int j = System.Array.IndexOf(of, i);
                if (j >= 0) row.Glow(j, Lit, level);
            }
        }
        s.Row.GlowBands(Ember, faint ? 0.35f : 0f);
        if (s.Storm && s.Sparks == null && s.Part != null) s.Sparks = ItemAuras.Sparks(s.Part, Lit);
        else if (!s.Storm && s.Sparks != null)
        {
            s.Sparks.Remove();
            s.Sparks = null;
        }
    }

    private static void Undraw(Seen s)
    {
        if (s.Row != null) s.Row.Remove();
        foreach (var (row, _) in s.Extra)
            if (row != null) row.Remove();
        s.Extra.Clear();
        if (s.Shimmer != null) s.Shimmer.Remove();
        if (s.Sparks != null) s.Sparks.Remove();
        s.Row = null;
        s.Shimmer = s.Sparks = null;
        s.Part = null;
    }
}
