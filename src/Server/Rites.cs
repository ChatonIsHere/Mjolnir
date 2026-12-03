using System.Collections.Generic;
using Alta.Impact;
using UnityEngine;

namespace Runeforged;

// Forging rites: things laid on an anvil, struck by a smith's charged hammer, become magic. The strike is a Power
// Strike from any hammer the smith holds, or a hit from their own attuned hammer charged by Stormcaller. Only a rite's
// own ingredient on the anvil (a Crystal Gem Blue to enchant, a Smelter Gem to forge a legendary) makes a strike a
// rite, so ordinary Power Strikes on hot metal go on as the game made them.
internal static class Rites
{
    public const uint CrystalGemBlue = 8002;
    // How far from the struck point things count as laid on the anvil, and how soon after a rite the smith can try again.
    private const float LaidMeters = 1.2f, RestSeconds = 1f;
    private static readonly Color EnchantColour = new(0.35f, 0.6f, 1f);
    private static readonly Collider[] Found = new Collider[128];
    private static readonly List<Pickup> Laid = new(), Extras = new();
    // Players who just struck a rite, and until when they rest (one swing hits the anvil and what's on it).
    private static readonly Dictionary<int, float> Resting = new();

    public static int Count => Resting.Count;

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) Resting.Remove(player.UserInfo.Identifier);
    }

    // From Hits, for every tool hit: a smith's charged hammer striking an anvil or something on it.
    public static void Hit(ImpactDetector detector, ImpactHitWithTool hit)
    {
        var tool = hit.Tool.Pickup;
        var hammer = tool.CraftingPart?.GetTopLevel()?.Pickup ?? tool;
        if (!hammer.IsInteractedWith || Weight.Holder(hammer) is not { UserInfo: not null } smith) return;
        if (!Skills.Has(smith, Skills.Enchanter)) return;
        var recipe = Recipes.Match(hammer);
        if (recipe == null || Metals.DefOf(hammer, recipe).Class != WeaponClass.Hammer) return;
        int id = smith.UserInfo.Identifier;
        if (Resting.TryGetValue(id, out float until) && Time.time < until) return;
        var b = Hammers.Of(hammer);
        bool storm = b is { Trial: false } && b.Owner == id && b.Overcharged;
        var power = Hits.Charged(smith, hammer, out _) as PowerStrike;
        if (!storm && power == null) return;
        if (!Forge.OnAnvil(hit.Point)) return;
        if (!Strike(smith, hammer, hit.Point, out string done)) return;
        Resting[id] = Time.time + RestSeconds;
        // The charge is spent whether it took or fizzled.
        if (power != null) power.SendConsumed(hammer.Entity, smith);
        else
        {
            b.Overcharge -= Config.LightForgeCharge;
            if (b.Overcharge < 0.05f) Stormcall.EndOvercharge(b);
            else Stormcall.SendCharge(b);
        }
        Wire.Send(smith, WireKind.Note, 0, false, done);
    }

    // What's laid by the struck point: a rite if a rite's ingredient is there (false: nothing to do). done says how it
    // went, for the smith.
    public static bool Strike(Player smith, Pickup hammer, Vector3 at, out string done)
    {
        done = null;
        Gather(at, hammer);
        try
        {
            // The gem or core nearest the strike.
            Pickup gem = null, core = null;
            foreach (var p in Laid)
            {
                if (p.Entity?.Prefab == null) continue;
                if (p.Entity.Prefab.Hash == CrystalGemBlue) gem = Nearer(at, gem, p);
                else if (Legends.RankOf(p) > 0) core = Nearer(at, core, p);
            }
            // Both laid: the one struck nearer decides.
            if (core != null && Nearer(at, gem, core) == core) done = Legendary(smith, at, core);
            else if (gem != null) done = Enchanting(smith, at, gem);
            else return false;
            return true;
        }
        finally
        {
            Laid.Clear();
        }
    }

    // A mundane weapon and a Crystal Gem Blue: the weapon is enchanted.
    private static string Enchanting(Player smith, Vector3 at, Pickup gem)
    {
        // The mundane weapon nearest the gem.
        Pickup weapon = null;
        string kind = null;
        bool magic = false;
        float best = float.MaxValue;
        foreach (var p in Laid)
        {
            if (p == gem || Recipes.KindOf(p) is not { } k) continue;
            if (Store.Of(p) != null)
            {
                magic = true;
                continue;
            }
            float d = (p.transform.position - gem.transform.position).sqrMagnitude;
            if (d >= best) continue;
            best = d;
            weapon = p;
            kind = k;
        }
        if (weapon == null) return Fizzle(smith, at, "enchanting", magic ? "the weapon on the anvil is already magic" : "no weapon lies on the anvil with the gem");
        if (!Sky.Open(at)) return Fizzle(smith, at, "enchanting", "the anvil isn't under open sky");
        var anvil = weapon.transform.position;
        gem.Entity.SceneDestroy();
        var print = Store.Enchant(weapon, kind, Tier.Enchanted);
        Runeworks.Rituals.Forge(anvil, EnchantColour);
        Core.Log.Msg($"{smith.UserInfo.Username} forged {print.What} at {anvil:F1}.");
        return $"Enchanted: the {Metals.DefOf(print, Recipes.Match(weapon)).Class.ToString().ToLowerInvariant()} is magic now. Attune to it at its shrine.";
    }

    // A magic weapon and a forge core, at a legendary site (in a storm, with TownRain): an enchanted weapon becomes a
    // rank I legendary with Smelter Gem 1, and a legendary goes up a rank with the next gem.
    private static string Legendary(Player smith, Vector3 at, Pickup core)
    {
        int rank = Legends.RankOf(core);
        string no = !Skills.Has(smith, Skills.Legendsmith) ? "it takes Legendsmith"
            : !Legends.AtSite(at) ? "this anvil isn't at a legendary site"
            : !Sky.Open(at) ? "the anvil isn't under open sky"
            : Storm.Weather && Storm.Strength < Config.LegendaryStorm ? $"it needs a storm past {Config.LegendaryStorm:P0} strength (now {Storm.Strength:P0})"
            : null;
        if (no != null) return Fizzle(smith, at, "legendary", no);
        // The magic weapon nearest the core: a legendary goes up a rank, an enchanted one becomes legendary.
        Pickup weapon = null;
        foreach (var p in Laid)
            if (Store.Of(p) != null) weapon = Nearer(core.transform.position, weapon, p);
        var print = Store.Of(weapon);
        var recipe = weapon == null ? null : Recipes.Match(weapon);
        if (weapon == null) return Fizzle(smith, at, "legendary", "no magic weapon lies on the anvil with the core (enchant it first)");
        Definition legend;
        if (print.Legend.Length > 0)
        {
            legend = Weapons.Find(print.Legend);
            string name = legend?.Name ?? print.Legend;
            if (print.Rank >= 3) return Fizzle(smith, at, "legendary", $"{name} is rank III already");
            if (rank != print.Rank + 1) return Fizzle(smith, at, "legendary", $"a rank {Fingerprint.Roman(print.Rank)} {name} needs Smelter Gem {print.Rank + 1}");
            print.Rank = rank;
            Store.Changed();
        }
        else
        {
            if (rank != 1) return Fizzle(smith, at, "legendary", "a new legendary needs Smelter Gem 1");
            legend = Legends.For(weapon, recipe, print, Laid, Extras, out string why);
            if (legend == null || !Legends.Remake(legend, weapon, recipe, Extras, out why))
            {
                Extras.Clear();
                return Fizzle(smith, at, "legendary", why);
            }
            Extras.Clear();
            Store.Enchant(weapon, print.Recipe, Tier.Legendary, legend.Id, 1);
        }
        if (Hammers.Of(weapon) is { } bound) Metals.Apply(bound);
        var anvil = weapon.transform.position;
        core.Entity.SceneDestroy();
        Runeworks.Rituals.Forge(anvil, Legends.Colour(rank), 1.5f + 0.5f * rank);
        if (Hammers.Of(weapon) is { } b) Wire.SendToAll(WireKind.Bound, b.Entity.Identifier, true);
        Core.Log.Msg($"{smith.UserInfo.Username} forged {print.What} at {anvil:F1}.");
        return rank == 1 ? $"Forged {legend.Name}, rank I." : $"{legend.Name} is rank {Fingerprint.Roman(rank)} now.";
    }

    private static string Fizzle(Player smith, Vector3 at, string rite, string why)
    {
        Runeworks.Rituals.Fizzle(at);
        Core.Log.Msg($"{smith.UserInfo.Username}'s {rite} strike fizzled: {why}.");
        if (Config.Debug)
            foreach (var p in Laid)
                Core.Log.Msg($"  laid: {p.Entity?.name} ({p.Entity?.Prefab?.Hash}), {Metals.Of(p.CraftingPart)}, "
                    + $"{(p.CraftingPart?.ConnectedTo != null ? "joined" : "loose")}, {(p.transform.position - at).magnitude:F2} m.");
        return $"The {rite} rite fizzled: {why}.";
    }

    private static Pickup Nearer(Vector3 at, Pickup had, Pickup p) =>
        had == null || (p.transform.position - at).sqrMagnitude < (had.transform.position - at).sqrMagnitude ? p : had;

    // The loose items (whole, not held or put away) by the point, but the hammer.
    private static void Gather(Vector3 at, Pickup hammer)
    {
        Laid.Clear();
        int n = Physics.OverlapSphereNonAlloc(at, LaidMeters, Found, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var pickup = Found[i]?.attachedRigidbody?.GetComponentInParent<Pickup>();
            Found[i] = null;
            var top = pickup == null ? null : pickup.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
            if (top == null || top == hammer || top.Entity == null || top.IsInteractedWith || top.IsDocked || Laid.Contains(top)) continue;
            Laid.Add(top);
        }
    }
}
