using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// Grippy (a client-only sliding-grip mod) re-reports a slid grip as a drop and a grab of the same item by the same
// hand. Its client marks the drop first (Wire Regrab), and that release isn't a throw, a trial throw or the end of an
// empowered hold. A mark only covers the sender's own next release of that item, for a moment.
internal static class Regrab
{
    private const float Window = 1f;
    // (player, item entity) -> until when.
    private static readonly Dictionary<(int, uint), float> Marks = new();
    private static readonly List<(int, uint)> Expired = new();

    public static int Count => Marks.Count;

    public static void Start() => Wire.FromClient += (player, m) =>
    {
        if ((WireKind)m.Kind != WireKind.Regrab || player?.UserInfo == null || m.Entity == 0) return;
        Sweep();
        Marks[(player.UserInfo.Identifier, m.Entity)] = Time.time + Window;
    };

    // Whether this release is a Grippy re-grab; it uses the mark up.
    public static bool Take(Player player, Pickup pickup)
    {
        if (Marks.Count == 0 || player?.UserInfo == null || pickup?.Entity == null) return false;
        var key = (player.UserInfo.Identifier, pickup.Entity.Identifier);
        if (!Marks.TryGetValue(key, out float until)) return false;
        Marks.Remove(key);
        return Time.time <= until;
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo == null || Marks.Count == 0) return;
        int id = player.UserInfo.Identifier;
        Expired.Clear();
        foreach (var key in Marks.Keys)
            if (key.Item1 == id) Expired.Add(key);
        foreach (var key in Expired) Marks.Remove(key);
    }

    // Marks whose release never came (the item wasn't a hammer, or the grab didn't reach us).
    private static void Sweep()
    {
        if (Marks.Count == 0) return;
        float now = Time.time;
        Expired.Clear();
        foreach (var pair in Marks)
            if (now > pair.Value) Expired.Add(pair.Key);
        foreach (var key in Expired) Marks.Remove(key);
    }
}
