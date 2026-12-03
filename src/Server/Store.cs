using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Alta.Chunks;
using Alta.Crafting;
using MelonLoader.Utils;
using UnityEngine;

namespace Runeforged;

// Where a bound weapon was last seen. The game gives items new ids each time they load, so a weapon is recognised
// again by owner, recipe, place and wear.
internal sealed class Fingerprint
{
    public int Owner;
    public Hand Hand;
    public string OwnerName;
    public string Recipe;
    public Vector3 Position;
    public float Integrity;
    public string Chunk;
    public bool Tassel;
    public uint Wrap;
}

// Bindings that survive restarts and unloaded chunks, in UserData/Runeforged/bindings.tsv.
internal static class Store
{
    // How far a loaded hammer may be from where it was last seen and still be the same one.
    private const float MatchMeters = 3f;

    private static readonly Dictionary<long, Fingerprint> Prints = new();
    // Loaded hammers to check against parked bindings on the next tick.
    private static readonly HashSet<CraftingPart> Loaded = new();
    private static readonly List<CraftingPart> LoadedScratch = new();
    private static readonly StringBuilder Text = new();
    private static bool _dirty;
    private static float _nextRefresh;
    private static string _file;

    public static int Count => Prints.Count;
    public static IEnumerable<Fingerprint> AllPrints => Prints.Values;

    public static int Parked
    {
        get
        {
            int n = 0;
            foreach (var p in Prints.Values)
                if (Hammers.Of(p.Owner, p.Hand) == null) n++;
            return n;
        }
    }

    public static Fingerprint Of(int owner, Hand hand) => Prints.TryGetValue(Hammers.Slot(owner, hand), out var p) ? p : null;

    // Attuned in that hand: loaded, or parked to be found again.
    public static bool Has(int owner, Hand hand) => Hammers.Of(owner, hand) != null || Of(owner, hand) != null;

    public static bool HasAny(int owner) => Has(owner, Hand.Left) || Has(owner, Hand.Right);

    public static void Load()
    {
        _file = Path.Combine(MelonEnvironment.UserDataDirectory, "Runeforged", "bindings.tsv");
        if (!File.Exists(_file)) return;
        foreach (var line in File.ReadAllLines(_file))
        {
            var f = line.Split('\t');
            if (f.Length < 9 || line.StartsWith("#")) continue;
            try
            {
                var p = new Fingerprint
                {
                    Owner = int.Parse(f[0], CultureInfo.InvariantCulture),
                    Hand = Hands.Parse(f[1]) ?? throw new FormatException($"no hand called {f[1]}"),
                    OwnerName = f[2],
                    Recipe = f[3],
                    Position = new Vector3(Num(f[4]), Num(f[5]), Num(f[6])),
                    Integrity = Num(f[7]),
                    Chunk = f[8],
                    Tassel = f.Length > 9 && f[9].StartsWith("tassel", StringComparison.Ordinal),
                    Wrap = f.Length > 9 && f[9].StartsWith("tassel:", StringComparison.Ordinal) && uint.TryParse(f[9].Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint wrap) ? wrap : 0u,
                };
                Prints[Hammers.Slot(p.Owner, p.Hand)] = p;
            }
            catch (Exception e)
            {
                Core.Log.Warning($"Skipped a line of {_file}: {e.Message}");
            }
        }
        Core.Log.Msg($"{Prints.Count} binding(s) to find again as their hammers load.");
    }

    private static float Num(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    public static void Changed() => _dirty = true;

    public static void Forget(int owner, Hand hand)
    {
        if (Prints.Remove(Hammers.Slot(owner, hand))) _dirty = true;
    }

    // A hammer whose chunk is unloading: remember exactly where, to find it again.
    public static void Park(Bound b)
    {
        Refresh(b);
        _dirty = true;
        if (Config.Debug && Prints.TryGetValue(Hammers.Slot(b.Owner, b.Hand), out var p))
            Core.Log.Msg($"Parked {b.OwnerName}'s hammer at {p.Position:F1} in {p.Chunk} (entity chunk {b.Entity?.Chunk?.ChunkIdentifier ?? "none"}, "
                + $"position chunk {LocationChunkHelper.GetBestContaining(p.Position)?.ChunkIdentifier ?? "none"}).");
    }

    public static void Track(Bound b) => Refresh(b);

    private static void Refresh(Bound b)
    {
        if (b.Trial || b.Entity == null) return;
        if (!Prints.TryGetValue(Hammers.Slot(b.Owner, b.Hand), out var p))
        {
            p = new Fingerprint { Owner = b.Owner, Hand = b.Hand };
            Prints[Hammers.Slot(b.Owner, b.Hand)] = p;
            _dirty = true;
        }
        var pos = b.Entity.transform.position;
        float integrity = Integrity(b.Pickup);
        string chunk = b.Entity.Chunk?.ChunkIdentifier;
        if (string.IsNullOrEmpty(chunk)) chunk = p.Chunk ?? "";
        if ((pos - p.Position).sqrMagnitude > 1f || integrity != p.Integrity || chunk != p.Chunk || p.Recipe != b.Recipe.Name
            || p.OwnerName != b.OwnerName || p.Tassel != b.Tassel || p.Wrap != b.Wrap)
        {
            p.Tassel = b.Tassel;
            p.Wrap = b.Wrap;
            p.Position = pos;
            p.Integrity = integrity;
            p.Chunk = chunk;
            p.Recipe = b.Recipe.Name;
            p.OwnerName = b.OwnerName;
            _dirty = true;
        }
    }

    public static float Integrity(Pickup pickup) => pickup?.GetComponent<DurabilityModule>()?.Integrity ?? 0f;

    // A part finished loading with its joints: check it on the next tick, once the whole hammer is in.
    public static void Crafted(CraftingPart part, bool isLoad)
    {
        // Only a head or handle: a chunk loading brings thousands of parts, and only hammers can match.
        if (isLoad && part?.Entity?.Prefab != null && Prints.Count > Hammers.Count && Recipes.CouldBeTop(part.Entity.Prefab.Hash))
            Loaded.Add(part);
    }

    public static void Tick()
    {
        if (Loaded.Count > 0) MatchLoaded();
        if (Time.realtimeSinceStartup >= _nextRefresh)
        {
            _nextRefresh = Time.realtimeSinceStartup + 30f;
            foreach (var b in Hammers.All) Refresh(b);
        }
        if (_dirty) Write();
    }

    private static void MatchLoaded()
    {
        LoadedScratch.Clear();
        LoadedScratch.AddRange(Loaded);
        Loaded.Clear();
        foreach (var part in LoadedScratch)
        {
            if (part == null) continue;
            var top = part.GetTopLevel();
            var pickup = top?.Pickup;
            if (pickup == null || Hammers.Of(pickup) != null) continue;
            var recipe = Recipes.Match(pickup);
            if (recipe == null) continue;
            var print = Closest(recipe, pickup);
            if (print == null) continue;
            // Binding refreshes the print from the hammer, so what it remembers is read first.
            bool tassel = print.Tassel;
            uint wrap = print.Wrap;
            var found = Hammers.Bind(print.Owner, print.OwnerName, print.Hand, pickup, recipe, trial: false);
            found.Tassel = tassel;
            found.Wrap = wrap;
            Track(found);
            Tassel.Send(found);
            Core.Log.Msg($"Found {print.OwnerName}'s bound hammer again.");
        }
        LoadedScratch.Clear();
    }

    private static Fingerprint Closest(HammerRecipe recipe, Pickup pickup)
    {
        var pos = pickup.transform.position;
        float integrity = Integrity(pickup);
        Fingerprint best = null;
        float bestScore = float.MaxValue;
        foreach (var p in Prints.Values)
        {
            if (p.Recipe != recipe.Name || Hammers.Of(p.Owner, p.Hand) != null) continue;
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

    // Loads the chunk a parked hammer is in, so a recall can reach it. Server only, from the main thread.
    public static async void LoadChunkOf(int owner, Hand hand)
    {
        try
        {
            if (!Prints.TryGetValue(Hammers.Slot(owner, hand), out var p)) return;
            // The chunk it was recorded in and the one its last position is in: a chunk's name isn't always there
            // while it unloads, so load whichever of the two isn't loaded.
            Chunk.ChunksByIdentifier.TryGetValue(p.Chunk ?? "", out var named);
            var placed = LocationChunkHelper.GetBestContaining(p.Position);
            Chunk first = null, second = null;
            foreach (var c in new[] { named, placed })
            {
                if (c == null || c.IsLoaded) continue;
                if (Config.Debug) Core.Log.Msg($"Loading {c.ChunkIdentifier} to reach {p.OwnerName}'s hammer.");
                await c.ForceLoad();
                if (first == null) first = c;
                else second = c;
                if (Hammers.Of(owner, hand) != null) break;
            }
            if (first == null)
            {
                Core.Log.Warning($"{p.OwnerName}'s hammer wasn't found: {named?.ChunkIdentifier ?? "no recorded chunk"} and "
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
            Core.Log.Error($"Loading a parked hammer's chunk: {e}");
        }
    }

    public static void Write()
    {
        _dirty = false;
        if (_file == null) return;
        try
        {
            Text.Clear();
            Text.Append("# owner\thand\tname\trecipe\tx\ty\tz\tintegrity\tchunk\ttassel\n");
            foreach (var p in Prints.Values)
                Text.Append(p.Owner.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(Hands.Name(p.Hand)).Append('\t')
                    .Append(Clean(p.OwnerName)).Append('\t').Append(Clean(p.Recipe)).Append('\t')
                    .Append(p.Position.x.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(p.Position.y.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(p.Position.z.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(p.Integrity.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(Clean(p.Chunk)).Append('\t').Append(!p.Tassel ? "-" : p.Wrap != 0 ? "tassel:" + p.Wrap.ToString(CultureInfo.InvariantCulture) : "tassel").Append('\n');
            Directory.CreateDirectory(Path.GetDirectoryName(_file));
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, Text.ToString());
            if (File.Exists(_file)) File.Replace(tmp, _file, null);
            else File.Move(tmp, _file);
        }
        catch (Exception e)
        {
            Core.Log.Error($"Couldn't save bindings: {e.Message}");
        }
    }

    // The final save, while the hammers are still where the world save put them.
    public static void Shutdown()
    {
        foreach (var b in Hammers.All) Refresh(b);
        Write();
    }

    private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
}
