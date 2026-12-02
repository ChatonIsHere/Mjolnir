using System.Collections.Generic;
using Alta.Intelligence;
using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// Knocking creatures down with the game's own stun (a few kinds have one; nothing in the game calls it). The server
// can't read a creature's current action, so it keeps its own record of who it stunned and until when.
internal static class Stun
{
    private const float PruneSeconds = 10f;
    private static readonly Dictionary<uint, float> Until = new();
    private static readonly List<uint> Old = new();
    private static float _nextPrune;

    public static int Count => Until.Count;

    public static Agent AgentOf(NetworkEntity root) => root != null ? root.GetComponentInChildren<Agent>() : null;

    // Stuns it for this long, if it's a kind that can be stunned and still alive.
    public static bool Hit(NetworkEntity root, float seconds)
    {
        var agent = AgentOf(root);
        if (agent == null || seconds <= 0f || root.IsBeingDestroyed) return false;
        var health = root.GetComponentInChildren<HealthObject>();
        if (health != null && health.Health <= 0f) return false;
        switch (agent)
        {
            case Turabada t: t.Stun(1f); break;
            case Babu x: x.Stun(1f); break;
            case GreaterGotera g: g.Stun(1f); break;
            case Gotera g: g.Stun(1f); break;
            case Dragonfly d: d.Stun(1f); break;
            default: return false;
        }
        float until = Time.time + seconds;
        if (!Until.TryGetValue(root.Identifier, out float was) || was < until) Until[root.Identifier] = until;
        if (Config.Debug) Core.Log.Msg($"Stunned {root.SafeName} for {seconds:F1} s.");
        return true;
    }

    public static bool Stunned(NetworkEntity root) =>
        root != null && Until.TryGetValue(root.Identifier, out float until) && Time.time < until;

    public static void Tick()
    {
        if (Until.Count == 0 || Time.time < _nextPrune) return;
        _nextPrune = Time.time + PruneSeconds;
        Old.Clear();
        foreach (var pair in Until)
            if (Time.time >= pair.Value) Old.Add(pair.Key);
        foreach (var id in Old) Until.Remove(id);
        Old.Clear();
    }
}
