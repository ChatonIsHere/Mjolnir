using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Runeforged;

// Tells every game which loaded items are magic, with their runes and which of them glow (Wire Magic), so the runes
// show on them for everyone. Sent when it changes (checked each second) and all again every ResendSeconds, for players
// who join or come into range.
internal static class RuneMarks
{
    private const float CheckSeconds = 1f, ResendSeconds = 10f;
    private static readonly Dictionary<uint, string> Sent = new();
    private static readonly Dictionary<uint, string> Now = new();
    private static readonly List<uint> Gone = new();
    private static readonly StringBuilder Text = new();
    private static float _nextCheck, _nextResend;

    public static int Count => Sent.Count;

    public static void Tick()
    {
        float now = Time.time;
        if (now < _nextCheck) return;
        _nextCheck = now + CheckSeconds;
        bool all = now >= _nextResend;
        if (all) _nextResend = now + ResendSeconds;
        Now.Clear();
        foreach (var p in Store.AllPrints)
        {
            if (p.Pickup == null || p.Pickup.Entity == null || p.Pickup.Entity.IsBeingDestroyed) continue;
            Now[p.Pickup.Entity.Identifier] = Describe(p);
        }
        foreach (var pair in Now)
        {
            if (!all && Sent.TryGetValue(pair.Key, out var had) && had == pair.Value) continue;
            Wire.SendToAll(WireKind.Magic, pair.Key, true, text: pair.Value);
        }
        Gone.Clear();
        foreach (var id in Sent.Keys)
            if (!Now.ContainsKey(id)) Gone.Add(id);
        foreach (var id in Gone) Wire.SendToAll(WireKind.Magic, id, false);
        Sent.Clear();
        foreach (var pair in Now) Sent[pair.Key] = pair.Value;
        Now.Clear();
        Gone.Clear();
    }

    // "legend;rank;rune,rune,...;glow;storm": the legend's id ("" if enchanted), its rank, its runes in order, a bit for
    // each rune that glows, and 1 while a rank III legendary is out in a storm (it sparks).
    private static string Describe(Fingerprint p)
    {
        var def = Metals.DefOf(p, Recipes.Match(p.Pickup));
        var marks = Futhark.Of(def);
        var owner = p.Attuned ? Online(p.Owner) : null;
        uint glow = 0;
        Text.Clear();
        Text.Append(p.Legend).Append(';').Append(p.Rank).Append(';');
        for (int i = 0; i < marks.Length; i++)
        {
            if (i > 0) Text.Append(',');
            Text.Append(marks[i].Rune);
            if (owner != null && Skills.CanUse(owner, def) && marks[i].Lit(owner)) glow |= 1u << i;
        }
        bool storm = p.Rank >= 3 && Storm.Strength >= Config.LegendaryStorm;
        return Text.Append(';').Append(glow).Append(';').Append(storm ? '1' : '0').ToString();
    }

    public static Player Online(int id)
    {
        foreach (var p in Player.AllPlayers)
            if (p is Player player && player.UserInfo != null && player.UserInfo.Identifier == id) return player;
        return null;
    }

    public static void Clear()
    {
        Sent.Clear();
        Now.Clear();
    }

    // The runes on a magic item, in order (none if it isn't one).
    public static Futhark.Mark[] Of(Pickup item)
    {
        var top = item?.CraftingPart?.GetTopLevel()?.Pickup ?? item;
        return Store.Of(top) is { } p ? Futhark.Of(Metals.DefOf(p, Recipes.Match(p.Pickup))) : Futhark.Of(null);
    }

    // What a rune stands for fired: it flares on the item, for everyone in range.
    public static void Flare(Pickup item, int rune)
    {
        var top = item?.CraftingPart?.GetTopLevel()?.Pickup ?? item;
        if (top?.Entity != null && Sent.ContainsKey(top.Entity.Identifier)) Wire.SendToAll(WireKind.Flare, top.Entity.Identifier, true, (uint)rune);
    }
}
