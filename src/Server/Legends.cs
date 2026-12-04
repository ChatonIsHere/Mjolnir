using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Alta.Crafting;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// The legendary rite's side: forge cores, legendary sites, and what each legendary is forged from and how the rite
// remakes it.
internal static class Legends
{
    // The combat trials' Smelter Gems 1-3: a legendary's rank I-III.
    public static readonly uint[] Cores = { 34986, 41638, 46508 };
    private static readonly Color[] Colours = { new(1f, 0.85f, 0.4f), new(0.6f, 0.85f, 1f), new(1f, 0.4f, 1f) };
    private static readonly List<Vector3> SiteList = new();
    private static string _sitesRead;

    // A legendary's rank over its enchanted version: damage and throw speed +10% a rank, recalls 20/35/50% faster.
    private static readonly float[] RecallBoost = { 1f, 1.2f, 1.35f, 1.5f };

    public static float Damage(int rank) => 1f + 0.1f * Mathf.Clamp(rank, 0, 3);

    public static float Speed(int rank) => 1f + 0.1f * Mathf.Clamp(rank, 0, 3);

    public static float Recall(int rank) => RecallBoost[Mathf.Clamp(rank, 0, 3)];

    // The rank this core forges (1-3), or 0 if it isn't one.
    public static int RankOf(Pickup p) => p?.Entity?.Prefab == null ? 0 : Array.IndexOf(Cores, p.Entity.Prefab.Hash) + 1;

    public static Color Colour(int rank) => Colours[Mathf.Clamp(rank, 1, 3) - 1];

    // The legendary sites, from LegendarySites ("x,y,z; x,y,z").
    public static List<Vector3> Sites
    {
        get
        {
            string text = Config.LegendarySites;
            if (text == _sitesRead) return SiteList;
            _sitesRead = text;
            SiteList.Clear();
            foreach (var one in (text ?? "").Split(';'))
            {
                var f = one.Split(',');
                if (f.Length == 3 && float.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    && float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                    && float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                    SiteList.Add(new Vector3(x, y, z));
            }
            return SiteList;
        }
    }

    // Each site gets an anvil if none stands there, the first time a player comes near it (its ground is loaded then).
    private const float AnvilCheckMeters = 40f, AnvilCheckSeconds = 5f;
    private static readonly HashSet<Vector3> Anvilled = new();
    private static float _nextAnvilCheck;

    public static void Tick()
    {
        if (Time.time < _nextAnvilCheck) return;
        _nextAnvilCheck = Time.time + AnvilCheckSeconds;
        foreach (var site in Sites)
        {
            if (Anvilled.Contains(site)) continue;
            bool near = false;
            foreach (var p in Player.AllPlayers)
                if (p is Player player && player.PlayerController is { } pc && (pc.PlayerFeetPosition - site).sqrMagnitude < AnvilCheckMeters * AnvilCheckMeters) near = true;
            if (!near) continue;
            Anvilled.Add(site);
            if (Forge.OnAnvil(site, Config.LegendarySiteRadius)) continue;
            SpawnHelper.Spawn(Forge.AnvilPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, site + Vector3.up * 0.2f, Quaternion.identity);
            Core.Log.Msg($"No anvil at the legendary site {site:F0}: one is set there.");
        }
    }

    public static bool AtSite(Vector3 at)
    {
        float r2 = Config.LegendarySiteRadius * Config.LegendarySiteRadius;
        foreach (var s in Sites)
            if ((s - at).sqrMagnitude <= r2) return true;
        return false;
    }

    public static void SetSites(List<Vector3> sites)
    {
        var s = new StringBuilder();
        foreach (var p in sites)
        {
            if (s.Length > 0) s.Append("; ");
            s.Append(p.x.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                .Append(p.y.ToString("F1", CultureInfo.InvariantCulture)).Append(',')
                .Append(p.z.ToString("F1", CultureInfo.InvariantCulture));
        }
        Config.SetLegendarySites(s.ToString());
    }

    // Which legendary this enchanted weapon becomes, with what lies beside it (extra: a part the rite forges on), or
    // null and why not.
    public static Definition For(Pickup weapon, HammerRecipe recipe, Fingerprint print, List<Pickup> laid, List<Pickup> extras, out string why)
    {
        extras.Clear();
        why = null;
        if (recipe == null && Recipes.IsBow(weapon.Entity?.Prefab?.Hash ?? 0))
        {
            // Ullr's Bow: a Metal Bow with two mythril Bow Blades on it.
            if (weapon.Entity.Prefab.Hash != Recipes.MetalBow || MythrilBlades(weapon) < 2) why = "Ullr's Bow needs a Metal Bow with two mythril Bow Blades";
            return why == null ? Weapons.Ullr : null;
        }
        if (recipe == null)
        {
            // A sword: Hofund is a gold great sword.
            if (HofundSword.BladeOf(weapon) == null) why = "Hofund needs a gold great sword blade";
            return why == null ? Weapons.Hofund : null;
        }
        Recipes.Parts(weapon, recipe, out var head, out _);
        if (recipe.Head.Kind == HeadKind.Spear)
        {
            if (!Metals.Is(head, "Mythril")) why = "Gungnir needs a mythril spear head";
            else if (Find(laid, Guard) is not { } guard) why = "Gungnir needs a Guard Pointy Ends laid beside the spear";
            else extras.Add(guard);
            return why == null ? Weapons.Gungnir : null;
        }
        if (recipe.Head.Kind == HeadKind.Pick)
        {
            // Brokkr's Pick: a mythril Pickaxe Head, and a Crystal Gem Blue set into it.
            if (!Metals.Is(head, "Mythril")) why = "Brokkr's Pick needs a mythril Pickaxe Head";
            else if (Find(laid, p => p.Entity?.Prefab != null && p.Entity.Prefab.Hash == Rites.CrystalGemBlue) is not { } gem) why = "Brokkr's Pick needs a Crystal Gem Blue laid beside the pick";
            else extras.Add(gem);
            return why == null ? Weapons.Brokkr : null;
        }
        if (recipe.Head.Kind == HeadKind.Axe && recipe.Handle.Prefab == Metals.MjolnirHandle)
        {
            if (!Metals.Is(head, "Mythril")) why = "Stormbreaker needs a mythril Axe Head GreatCurve";
            else if (Find(laid, MetalHead) is not { } hammer) why = "Stormbreaker needs a mythril Metal Hammer Head laid beside the axe";
            else if (Find(laid, p => Forge.IsPiece(p.CraftingPart)) is not { } piece) why = "Stormbreaker needs a Craft Piece Side (2 or 4 way) laid beside the axe";
            else
            {
                extras.Add(hammer);
                extras.Add(piece);
            }
            return why == null ? Weapons.Stormbreaker : null;
        }
        if (recipe.Head.Prefab == 43146 && recipe.Handle.Prefab == Metals.MjolnirHandle)
        {
            if (!Metals.Is(head, "Mythril")) why = "Mjolnir needs a mythril Hammer Head";
            else if (!(print.Tassel || Hammers.Of(weapon) is { Tassel: true })) why = "Mjolnir needs its tassel tied on";
            return why == null ? Weapons.Mjolnir : null;
        }
        why = "no legendary is forged from this: Mjolnir is a mythril Hammer Head on a Handle Medium Straight, tasselled; "
            + "Gungnir a mythril spear with a Guard Pointy Ends beside it; Stormbreaker a mythril Axe Head GreatCurve on a Handle Medium "
            + "Straight with a mythril Metal Hammer Head and a Craft Piece Side beside it; Hofund a gold great sword; Ullr's Bow a Metal Bow "
            + "with two mythril Bow Blades; Brokkr's Pick a mythril Pickaxe Head with a Crystal Gem Blue beside it";
        return null;
    }

    // Remakes the weapon as the legendary: Mjolnir turns full mythril; Gungnir's shaft turns white gold, with the guard
    // forged on below the head; Stormbreaker gets the hammer head on its side, on the craft piece; Hofund's guard and
    // handle turn gold to match its blade; Ullr's blades turn white gold; Brokkr's gem is set in.
    public static bool Remake(Definition legend, Pickup weapon, HammerRecipe recipe, List<Pickup> extras, out string why)
    {
        why = null;
        if (legend == Weapons.Hofund)
        {
            foreach (var part in weapon.GetComponentsInChildren<CraftingPart>())
                if (part.Entity?.Prefab != null && !HofundSword.IsBlade(part.Entity.Prefab.Hash)
                    && Metals.Holder(part) != null && !Metals.Set(part, "Gold")) why = "the hilt wouldn't take gold";
            return why == null;
        }
        if (legend == Weapons.Ullr)
        {
            // Its blades turn white gold (the rime is its aura).
            foreach (var part in weapon.GetComponentsInChildren<CraftingPart>())
                if (part.Entity?.Prefab != null && part.Entity.Prefab.Hash == Recipes.BowBlade && !Metals.Set(part, "White Gold Alloy"))
                    why = "the blades wouldn't take white gold";
            return why == null;
        }
        Recipes.Parts(weapon, recipe, out var head, out var handle);
        if (legend == Weapons.Brokkr)
        {
            // The gem goes into the head (its forge glow is its aura), and a handle that can turns gold.
            if (extras.Count < 1) why = "no gem";
            else
            {
                extras[0].Entity.SceneDestroy();
                if (Metals.Holder(handle) != null) Metals.Set(handle, "Gold");
            }
        }
        else if (legend == Weapons.Mjolnir)
        {
            if (!Metals.Set(handle, "Mythril")) why = "the handle wouldn't take mythril";
        }
        else if (legend == Weapons.Gungnir)
        {
            if (extras.Count < 1 || !ForgeOn(handle, extras[0].CraftingPart, head)) why = "the guard wouldn't go on the shaft";
            else if (!Metals.Set(handle, "White Gold Alloy")) why = "the shaft wouldn't take white gold";
        }
        else if (legend == Weapons.Stormbreaker)
        {
            if (extras.Count < 2 || !Forge.FuseSide(handle, extras[0].CraftingPart, extras[1].CraftingPart)) why = "the hammer head wouldn't go on the side";
        }
        if (why == null && Hammers.Of(weapon) is { } b)
        {
            Metals.Apply(b);
            Tassel.Send(b);
        }
        return why == null;
    }

    // Joins the part onto the free slot of `onto` nearest `near`, whatever its type (as forging does).
    private static bool ForgeOn(CraftingPart onto, CraftingPart part, CraftingPart near)
    {
        if (onto == null || part?.Insert == null || part.ConnectedTo != null) return false;
        JointSlot best = null;
        float bestD = float.MaxValue;
        var at = near != null ? near.transform.position : onto.transform.position;
        foreach (var slot in onto.Slots)
        {
            if (slot.IsUsed) continue;
            float d = (slot.transform.position - at).sqrMagnitude;
            if (d < bestD)
            {
                best = slot;
                bestD = d;
            }
        }
        return best != null && best.TryConnect(part, true);
    }

    private static bool Guard(Pickup p) =>
        p.Entity?.Prefab != null && p.Entity.Prefab.Hash == Recipes.Guard && p.CraftingPart != null && p.CraftingPart.ConnectedTo == null;

    // A loose mythril Metal Hammer Head with nothing on it.
    private static bool MetalHead(Pickup p) =>
        p.Entity?.Prefab != null && p.Entity.Prefab.Hash == 22876 && p.CraftingPart != null && p.CraftingPart.ConnectedTo == null
        && !Forge.HasParts(p.CraftingPart) && Metals.Is(p.CraftingPart, "Mythril");

    // How many mythril Bow Blades are on the bow.
    private static int MythrilBlades(Pickup bow)
    {
        int n = 0;
        foreach (var part in bow.GetComponentsInChildren<CraftingPart>())
            if (part.Entity?.Prefab != null && part.Entity.Prefab.Hash == Recipes.BowBlade && Metals.Is(part, "Mythril")) n++;
        return n;
    }

    private static Pickup Find(List<Pickup> laid, Func<Pickup, bool> want)
    {
        foreach (var p in laid)
            if (want(p)) return p;
        return null;
    }
}
