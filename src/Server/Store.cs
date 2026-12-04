using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Alta.Chunks;
using Alta.Crafting;
using Alta.Networking;
using MelonLoader.Utils;
using UnityEngine;

namespace Runeforged;

// One magic item: what it is (tier, legendary, rank), who it's attuned to if anyone, and where it was last seen. The
// game gives items new ids each time they load and saves nothing of ours with them, so an item is recognised again by
// recipe, place and wear.
internal sealed class Fingerprint
{
    // Attuned to (0: nobody) and with which hand.
    public int Owner;
    public Hand Hand;
    public string OwnerName = "";
    public Tier Tier = Tier.Enchanted;
    // A legendary's id (Weapons), and its rank (1-3); empty and 0 for an enchanted item.
    public string Legend = "";
    public int Rank;
    public string Recipe;
    public Vector3 Position;
    public float Integrity;
    public string Chunk;
    public bool Tassel;
    public uint Wrap;
    // The item while it's loaded (null while it's parked in an unloaded chunk or a logged-off player's bag).
    public Pickup Pickup;

    public bool Attuned => Owner != 0;
    public bool IsSword => Recipe != null && Recipe.StartsWith(Recipes.SwordKind, StringComparison.Ordinal);
    public bool IsBow => Recipe != null && Recipe.StartsWith(Recipes.BowKind, StringComparison.Ordinal);
    // A whole item rather than a head on a handle: called back by Fetch, not bound and thrown.
    public bool IsWhole => IsSword || IsBow;

    // "an enchanted Hammer Head on Rod Medium", "a rank II Mjolnir (Hammer Head on Handle Medium Straight)".
    public string What => Legend.Length > 0
        ? $"a rank {Roman(Rank)} {Weapons.Find(Legend)?.Name ?? Legend} ({Recipe})"
        : $"an enchanted {Recipe}";

    public static string Roman(int rank) => rank switch { 1 => "I", 2 => "II", 3 => "III", _ => rank.ToString() };
}

// Every magic item, loaded or not, kept across restarts and unloaded chunks in UserData/Runeforged/items.tsv.
internal static class Store
{
    // How far a loaded item may be from where it was last seen and still be the same one.
    private const float MatchMeters = 3f;

    private static readonly List<Fingerprint> Prints = new();
    // Loaded items by entity id.
    private static readonly Dictionary<uint, Fingerprint> ByEntity = new();
    // Loaded parts to check against parked items on the next tick.
    private static readonly HashSet<CraftingPart> Loaded = new();
    private static readonly List<CraftingPart> LoadedScratch = new();
    private static readonly List<Fingerprint> Gone = new();
    private static readonly StringBuilder Text = new();
    private static bool _dirty;
    private static float _nextRefresh;
    private static string _file;

    public static int Count => Prints.Count;
    public static int LoadedCount => ByEntity.Count;
    public static IEnumerable<Fingerprint> AllPrints => Prints;

    public static int Parked => Prints.Count - ByEntity.Count;

    // The item attuned to this owner's hand, loaded or parked.
    public static Fingerprint Of(int owner, Hand hand)
    {
        foreach (var p in Prints)
            if (p.Attuned && p.Owner == owner && p.Hand == hand) return p;
        return null;
    }

    // A loaded magic item's record, or null for a mundane one.
    public static Fingerprint Of(Pickup pickup) =>
        pickup?.Entity != null && ByEntity.TryGetValue(pickup.Entity.Identifier, out var p) ? p : null;

    // Attuned in that hand: loaded, or parked to be found again.
    public static bool Has(int owner, Hand hand) => Of(owner, hand) != null;

    public static bool HasAny(int owner) => Has(owner, Hand.Left) || Has(owner, Hand.Right);

    public static void Load()
    {
        _file = Path.Combine(MelonEnvironment.UserDataDirectory, "Runeforged", "items.tsv");
        if (!File.Exists(_file)) return;
        foreach (var line in File.ReadAllLines(_file))
        {
            var f = line.Split('\t');
            if (f.Length < 12 || line.StartsWith("#")) continue;
            try
            {
                var inv = CultureInfo.InvariantCulture;
                var p = new Fingerprint
                {
                    Owner = int.Parse(f[0], inv),
                    Hand = Hands.Parse(f[1]) ?? throw new FormatException($"no hand called {f[1]}"),
                    OwnerName = f[2],
                    Tier = (Tier)Enum.Parse(typeof(Tier), f[3]),
                    Legend = f[4] == "-" ? "" : f[4],
                    Rank = int.Parse(f[5], inv),
                    Recipe = f[6],
                    Position = new Vector3(Num(f[7]), Num(f[8]), Num(f[9])),
                    Integrity = Num(f[10]),
                    Chunk = f[11],
                    Tassel = f.Length > 12 && f[12].StartsWith("tassel", StringComparison.Ordinal),
                    Wrap = f.Length > 12 && f[12].StartsWith("tassel:", StringComparison.Ordinal) && uint.TryParse(f[12].Substring(7), NumberStyles.Integer, inv, out uint wrap) ? wrap : 0u,
                };
                Prints.Add(p);
            }
            catch (Exception e)
            {
                Core.Log.Warning($"Skipped a line of {_file}: {e.Message}");
            }
        }
        Core.Log.Msg($"{Prints.Count} magic item(s) to find again as they load.");
    }

    private static float Num(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    public static void Changed() => _dirty = true;

    // A newly made magic item (a rite, or a command).
    public static Fingerprint Enchant(Pickup pickup, string kind, Tier tier, string legend = "", int rank = 0)
    {
        if (Of(pickup) is { } had)
        {
            had.Tier = tier;
            had.Legend = legend ?? "";
            had.Rank = rank;
            _dirty = true;
            return had;
        }
        var p = new Fingerprint { Tier = tier, Legend = legend ?? "", Rank = rank, Recipe = kind };
        Prints.Add(p);
        Adopt(p, pickup);
        return p;
    }

    // Attunes the item's record to this owner's hand (making it an enchanted item if it wasn't magic); whatever that
    // hand had is no longer attuned.
    public static Fingerprint Attune(Pickup pickup, string kind, int owner, string ownerName, Hand hand)
    {
        var p = Of(pickup) ?? Enchant(pickup, kind, Tier.Enchanted);
        foreach (var other in Prints)
            if (other != p && other.Owner == owner && other.Hand == hand) other.Owner = 0;
        p.Owner = owner;
        p.OwnerName = ownerName ?? "";
        p.Hand = hand;
        _dirty = true;
        return p;
    }

    // No longer attuned to anyone; it stays magic.
    public static void Unattune(int owner, Hand hand)
    {
        var p = Of(owner, hand);
        if (p == null) return;
        p.Owner = 0;
        _dirty = true;
    }

    // Its magic is gone for good (destroyed, taken apart, or a command).
    public static void Forget(Fingerprint p)
    {
        if (p == null) return;
        Release(p);
        if (Prints.Remove(p)) _dirty = true;
    }

    private static void Adopt(Fingerprint p, Pickup pickup)
    {
        p.Pickup = pickup;
        ByEntity[pickup.Entity.Identifier] = p;
        pickup.Entity.DestroyedByScene += Destroyed;
        Refresh(p);
        _dirty = true;
    }

    // Not loaded any more: the item is parked where it was last seen.
    private static void Release(Fingerprint p)
    {
        if (p.Pickup == null) return;
        if (p.Pickup.Entity != null)
        {
            p.Pickup.Entity.DestroyedByScene -= Destroyed;
            ByEntity.Remove(p.Pickup.Entity.Identifier);
        }
        p.Pickup = null;
    }

    private static void Destroyed(NetworkEntity entity, bool isUnload) => Core.Guard("magic item destroyed", () =>
    {
        if (entity == null || !ByEntity.TryGetValue(entity.Identifier, out var p)) return;
        if (isUnload)
        {
            Refresh(p);
            Release(p);
            _dirty = true;
            if (Config.Debug)
                Core.Log.Msg($"Parked {p.What} at {p.Position:F1} in {p.Chunk} "
                    + $"(position chunk {LocationChunkHelper.GetBestContaining(p.Position)?.ChunkIdentifier ?? "none"}).");
        }
        else
        {
            Core.Log.Msg($"{Cap(p.What)}{(p.Attuned ? $" attuned to {p.OwnerName}" : "")} was destroyed: its magic is gone.");
            Forget(p);
        }
    });

    // A bound weapon's tassel and the rest, into its record.
    public static void Track(Bound b)
    {
        if (!b.Trial && Of(b.Pickup) is { } p) Refresh(p, b);
    }

    private static void Refresh(Fingerprint p, Bound b = null)
    {
        var pickup = p.Pickup;
        if (pickup == null || pickup.Entity == null) return;
        var pos = pickup.Entity.transform.position;
        float integrity = Integrity(pickup);
        string chunk = pickup.Entity.Chunk?.ChunkIdentifier;
        if (string.IsNullOrEmpty(chunk)) chunk = p.Chunk ?? "";
        if (b != null && (p.Tassel != b.Tassel || p.Wrap != b.Wrap || p.OwnerName != b.OwnerName))
        {
            p.Tassel = b.Tassel;
            p.Wrap = b.Wrap;
            p.OwnerName = b.OwnerName;
            _dirty = true;
        }
        if ((pos - p.Position).sqrMagnitude > 1f || integrity != p.Integrity || chunk != p.Chunk)
        {
            p.Position = pos;
            p.Integrity = integrity;
            p.Chunk = chunk;
            _dirty = true;
        }
    }

    // The top part's integrity, or the first part's that has one (a sword's handle has none, its blade does).
    public static float Integrity(Pickup pickup) =>
        pickup == null ? 0f : (pickup.GetComponent<DurabilityModule>() ?? pickup.GetComponentInChildren<DurabilityModule>())?.Integrity ?? 0f;

    // A part finished loading with its joints: check it on the next tick, once the whole item is in.
    public static void Crafted(CraftingPart part, bool isLoad)
    {
        // Only a part that can be a recipe's top: a chunk loading brings thousands of parts.
        if (isLoad && part?.Entity?.Prefab != null && Prints.Count > ByEntity.Count
            && (Recipes.CouldBeTop(part.Entity.Prefab.Hash) || HofundSword.IsBlade(part.Entity.Prefab.Hash) || Recipes.IsBow(part.Entity.Prefab.Hash)))
            Loaded.Add(part);
    }

    // A wooden Bow (no crafting part of its own) was made: check it on the next tick, as Crafted does a part.
    public static void BowMade(Bow bow)
    {
        if (bow != null && Prints.Count > ByEntity.Count) LoadedBows.Add(bow);
    }

    private static readonly HashSet<Bow> LoadedBows = new();

    public static void Tick()
    {
        if (LoadedBows.Count > 0)
        {
            foreach (var bow in LoadedBows)
                if (bow != null && bow.GetComponent<CraftingPart>() == null && bow.Entity != null) Match(bow.Pickup);
            LoadedBows.Clear();
        }
        if (Loaded.Count > 0) MatchLoaded();
        if (Time.realtimeSinceStartup >= _nextRefresh)
        {
            _nextRefresh = Time.realtimeSinceStartup + 30f;
            RefreshAll();
        }
        if (_dirty) Write();
    }

    // Where every loaded item is now; one taken apart (no longer its recipe) loses its magic.
    private static void RefreshAll()
    {
        Gone.Clear();
        foreach (var p in ByEntity.Values)
        {
            if (p.Pickup == null || p.Pickup.Entity == null || Recipes.KindOf(p.Pickup) != p.Recipe) Gone.Add(p);
            else Refresh(p, Hammers.Of(p.Pickup));
        }
        foreach (var p in Gone)
        {
            Core.Log.Msg($"{Cap(p.What)} was taken apart: its magic is gone.");
            if (p.Pickup != null && Hammers.Of(p.Pickup) is { } b) Hammers.Unbind(b, "it was taken apart", forget: true);
            Forget(p);
        }
        Gone.Clear();
    }

    private static void MatchLoaded()
    {
        LoadedScratch.Clear();
        LoadedScratch.AddRange(Loaded);
        Loaded.Clear();
        foreach (var part in LoadedScratch)
        {
            if (part == null) continue;
            Match(part.GetTopLevel()?.Pickup);
        }
        LoadedScratch.Clear();
    }

    private static void Match(Pickup pickup)
    {
        if (pickup?.Entity == null || Of(pickup) != null) return;
        string kind = Recipes.KindOf(pickup);
        if (kind == null) return;
        var print = Closest(kind, pickup);
        if (print == null) return;
        Adopt(print, pickup);
        // An attuned hammer (or spear) is bound again; an attuned sword or bow needs nothing more than its record.
        if (print.Attuned && Recipes.Match(pickup) is { } recipe) Found(print, pickup, recipe);
        else if (Config.Debug) Core.Log.Msg($"Found {print.What} again.");
    }

    // An attuned item loaded again: bound to its owner's hand as before, tassel and all.
    private static void Found(Fingerprint print, Pickup pickup, HammerRecipe recipe)
    {
        bool tassel = print.Tassel;
        uint wrap = print.Wrap;
        var found = Hammers.Bind(print.Owner, print.OwnerName, print.Hand, pickup, recipe, trial: false);
        found.Tassel = tassel;
        found.Wrap = wrap;
        Track(found);
        Tassel.Send(found);
        Core.Log.Msg($"Found {print.OwnerName}'s attuned {found.Def.Name.ToLowerInvariant()} again.");
    }

    private static Fingerprint Closest(string kind, Pickup pickup)
    {
        var pos = pickup.transform.position;
        float integrity = Integrity(pickup);
        Fingerprint best = null;
        float bestScore = float.MaxValue;
        foreach (var p in Prints)
        {
            if (p.Pickup != null || p.Recipe != kind) continue;
            float d = (p.Position - pos).magnitude;
            if (d > MatchMeters) continue;
            // Same place first, then the closest wear.
            float score = d + Mathf.Abs(p.Integrity - integrity) * 10f;
            if (score < bestScore)
            {
                best = p;
                bestScore = score;
            }
        }
        return best;
    }

    // Loads the chunk a parked attuned item is in, so a recall can reach it. Server only, from the main thread.
    public static async void LoadChunkOf(int owner, Hand hand)
    {
        try
        {
            var p = Of(owner, hand);
            if (p == null || p.Pickup != null) return;
            // The chunk it was recorded in and the one its last position is in: a chunk's name isn't always there
            // while it unloads, so load whichever of the two isn't loaded.
            Chunk.ChunksByIdentifier.TryGetValue(p.Chunk ?? "", out var named);
            var placed = LocationChunkHelper.GetBestContaining(p.Position);
            Chunk first = null, second = null;
            foreach (var c in new[] { named, placed })
            {
                if (c == null || c.IsLoaded) continue;
                if (Config.Debug) Core.Log.Msg($"Loading {c.ChunkIdentifier} to reach {p.OwnerName}'s weapon.");
                await c.ForceLoad();
                if (first == null) first = c;
                else second = c;
                if (Hammers.Of(owner, hand) != null) break;
            }
            if (first == null)
            {
                Core.Log.Warning($"{p.OwnerName}'s weapon wasn't found: {named?.ChunkIdentifier ?? "no recorded chunk"} and "
                    + $"{placed?.ChunkIdentifier ?? "no chunk"} at {p.Position:F1} are loaded already, or don't exist.");
                return;
            }
            // Once it's found, its leash holds them (and lets them go when it has left); not found, they go now.
            for (int i = 0; i < 50 && Hammers.Of(owner, hand) == null; i++) await System.Threading.Tasks.Task.Delay(100);
            var b = Hammers.Of(owner, hand);
            foreach (var c in new[] { first, second })
            {
                if (c == null) continue;
                if (b != null) Leash.Adopt(b, c);
                else c.IsForceLoaded = false;
            }
        }
        catch (Exception e)
        {
            Core.Log.Error($"Loading a parked weapon's chunk: {e}");
        }
    }

    public static void Write()
    {
        _dirty = false;
        if (_file == null) return;
        try
        {
            var inv = CultureInfo.InvariantCulture;
            Text.Clear();
            Text.Append("# owner\thand\tname\ttier\tlegend\trank\trecipe\tx\ty\tz\tintegrity\tchunk\ttassel\n");
            foreach (var p in Prints)
                Text.Append(p.Owner.ToString(inv)).Append('\t').Append(Hands.Name(p.Hand)).Append('\t')
                    .Append(Clean(p.OwnerName)).Append('\t').Append(p.Tier).Append('\t')
                    .Append(p.Legend.Length > 0 ? Clean(p.Legend) : "-").Append('\t').Append(p.Rank.ToString(inv)).Append('\t')
                    .Append(Clean(p.Recipe)).Append('\t')
                    .Append(p.Position.x.ToString("R", inv)).Append('\t')
                    .Append(p.Position.y.ToString("R", inv)).Append('\t')
                    .Append(p.Position.z.ToString("R", inv)).Append('\t')
                    .Append(p.Integrity.ToString("R", inv)).Append('\t')
                    .Append(Clean(p.Chunk)).Append('\t').Append(!p.Tassel ? "-" : p.Wrap != 0 ? "tassel:" + p.Wrap.ToString(inv) : "tassel").Append('\n');
            Directory.CreateDirectory(Path.GetDirectoryName(_file));
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, Text.ToString());
            if (File.Exists(_file)) File.Replace(tmp, _file, null);
            else File.Move(tmp, _file);
        }
        catch (Exception e)
        {
            Core.Log.Error($"Couldn't save the magic items: {e.Message}");
        }
    }

    // The final save, while the items are still where the world save put them.
    public static void Shutdown()
    {
        foreach (var p in ByEntity.Values) Refresh(p, Hammers.Of(p.Pickup));
        Write();
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

    private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
}
