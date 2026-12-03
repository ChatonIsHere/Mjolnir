using System;
using System.Collections.Generic;
using Alta.Chunks;
using UnityEngine;

namespace Runeforged;

// A flying hammer goes where no player is, and the game saves anything that moves into an unloaded chunk away into
// it. So while it flies, and for LeashSeconds after it lands, the chunk it's in and the one it's moving into are kept
// loaded, and it isn't let into a chunk until that chunk has loaded. Then it can always fly back when called. The same
// while it's held: a hand moving faster than chunks load (Thor flight, a teleport) would otherwise lose it.
internal static class Leash
{
    private const float Interval = 0.2f;
    // How many hammers hold each chunk we loaded; a chunk is let go when none do.
    private static readonly Dictionary<Chunk, int> Holds = new();

    public static int Count => Holds.Count;

    private static bool Active(Bound b) =>
        (b.Flying || Time.time < b.LeashUntil || b.Pickup.IsInteractedWith) && !b.Pickup.IsDocked;

    public static void Tick(Bound b)
    {
        float now = Time.time;
        if (b.Flying) b.LeashUntil = now + Config.LeashSeconds;
        if (now < b.NextLeash) return;
        b.NextLeash = now + Interval;
        if (!Active(b))
        {
            Release(b);
            return;
        }
        var current = b.Entity.Chunk;
        var at = LocationChunkHelper.GetBestContaining(b.Entity.FramePosition, current as LocationChunk);
        if (current != null) Hold(b, current);
        if (at != null) Hold(b, at);
        for (int i = b.Leashed.Count - 1; i >= 0; i--)
        {
            var c = b.Leashed[i];
            if (c != current && c != at) Let(b, i);
        }
    }

    // A chunk loaded for this hammer by someone else (the store, finding it again): this hammer holds it now.
    public static void Adopt(Bound b, Chunk c)
    {
        if (c == null || b.Leashed.Contains(c)) return;
        Holds[c] = Holds.TryGetValue(c, out int n) ? n + 1 : 1;
        b.Leashed.Add(c);
        b.LeashUntil = Mathf.Max(b.LeashUntil, Time.time + Config.LeashSeconds);
    }

    private static void Hold(Bound b, Chunk c)
    {
        if (b.Leashed.Contains(c)) return;
        if (Holds.TryGetValue(c, out int n)) Holds[c] = n + 1;
        else
        {
            // Force-loaded by something else already: leave it to that.
            if (c.IsForceLoaded) return;
            Holds[c] = 1;
            Load(c);
        }
        b.Leashed.Add(c);
    }

    private static async void Load(Chunk c)
    {
        try
        {
            await c.ForceLoad();
        }
        catch (Exception e)
        {
            Core.Log.Error($"Loading {c.ChunkIdentifier} for a flying hammer: {e.Message}");
        }
    }

    private static void Let(Bound b, int i)
    {
        var c = b.Leashed[i];
        b.Leashed.RemoveAt(i);
        if (!Holds.TryGetValue(c, out int n)) return;
        if (n > 1)
        {
            Holds[c] = n - 1;
            return;
        }
        Holds.Remove(c);
        if (c != null) c.IsForceLoaded = false;
    }

    public static void Release(Bound b)
    {
        for (int i = b.Leashed.Count - 1; i >= 0; i--) Let(b, i);
    }

    // Prefix on Chunker.EvaluateChunk: a leashed hammer stays in its chunk until the next one has loaded.
    public static bool Evaluate(Chunker __instance)
    {
        try
        {
            if (Hammers.Count == 0 || __instance.Parent != null) return true;
            var entity = __instance.NetworkEntity;
            if (entity == null || Hammers.OfEntity(entity.Identifier) is not { } b || b.Entity != entity || !Active(b)) return true;
            var pos = entity.FramePosition;
            var current = __instance.Chunk as LocationChunk;
            if (current != null && current.Bounds.Contains(pos)) return true;
            var next = LocationChunkHelper.GetBestContaining(pos, current);
            if (next == null || next == current || next.ContentManager.CurrentProcess == ContentState.Loaded) return true;
            Hold(b, next);
            return false;
        }
        catch (Exception e)
        {
            Core.Log.Error($"leash: {e.Message}");
            return true;
        }
    }
}
