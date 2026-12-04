using System.Collections.Generic;
using System.Globalization;
using Alta.Networking;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Heimdall's sight (a rank II Hofund held): the server sends who's near every half second (Wire Sight, ids with a P for
// players); each gets a Runeworks "seen" mark, through walls, until it isn't sent again.
internal static class SightView
{
    private const float ForgetSeconds = 0.8f;
    private const int Most = 40;
    private static readonly Color Creature = new(1f, 0.45f, 0.3f, 0.9f), Person = new(0.45f, 0.9f, 1f, 0.9f);
    private static readonly Dictionary<uint, (int handle, float seen)> Marks = new();
    private static readonly List<uint> Gone = new();
    private static bool _said;

    public static void Set(string ids)
    {
        if (!Settings.Sight || string.IsNullOrEmpty(ids)) return;
        var scene = NetworkSceneManager.Current;
        if (scene == null) return;
        float now = Time.time;
        foreach (var part in ids.Split(','))
        {
            bool player = part.Length > 0 && part[0] == 'P';
            if (!uint.TryParse(player ? part.Substring(1) : part, NumberStyles.None, CultureInfo.InvariantCulture, out uint id)) continue;
            if (Marks.TryGetValue(id, out var m))
            {
                Marks[id] = (m.handle, now);
                continue;
            }
            if (Marks.Count >= Most || scene.GetEntity(id) is not { } e) continue;
            int handle = Fx.Show("seen", e.transform.position,
                new FxOptions { Follow = e.transform, Duration = -1f, Color = player ? Person : Creature, Silent = true });
            if (handle == 0) continue;
            Marks[id] = (handle, now);
            if (!_said) Core.Log.Msg($"Heimdall's sight: marking {e.name} through walls.");
            _said = true;
        }
    }

    public static void Tick()
    {
        if (Marks.Count == 0) return;
        float now = Time.time;
        bool off = !Settings.Sight;
        foreach (var kv in Marks)
            if (off || now - kv.Value.seen > ForgetSeconds) Gone.Add(kv.Key);
        foreach (var id in Gone)
        {
            Fx.Stop(Marks[id].handle);
            Marks.Remove(id);
        }
        Gone.Clear();
    }

    public static void Clear()
    {
        foreach (var m in Marks.Values) Fx.Stop(m.handle);
        Marks.Clear();
    }
}
