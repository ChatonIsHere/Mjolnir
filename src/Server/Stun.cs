using System;
using System.Collections.Generic;
using System.Reflection;
using Alta.Intelligence;
using Alta.Networking;
using HarmonyLib;
using UnityEngine;

namespace Runeforged;

// Knocking creatures down with the game's own stun (a few kinds have one; nothing in the game calls it). The stun is an
// action that ends on a timer of its own (2 s for a Turabada, 4-8 s for a Babu), and starting it again replays the fall.
// So a stun already under way is lengthened instead, by moving that timer: the creature stays down without a jolt.
internal static class Stun
{
    private const float PruneSeconds = 10f;
    private static readonly Dictionary<uint, float> Until = new();
    // The stun action each creature was given, to tell it apart from whatever it does next.
    private static readonly Dictionary<uint, IActiveAction> Actions = new();
    private static readonly List<uint> Old = new();
    private static float _nextPrune;

    private static readonly FieldInfo FinishEntry = AccessTools.Field(typeof(BasicActiveAction<Agent>), "finishEntry");
    private static readonly MethodInfo SetDuration = AccessTools.Method(typeof(BasicActiveAction<Agent>), "SetDuration", new[] { typeof(float) });
    private static readonly MethodInfo CancelEntry = FindCancel();

    public static int Count => Until.Count;

    // What the creature is doing now, as the game names its action (for tests).
    public static string Doing(NetworkEntity root) => AgentOf(root)?.ActiveAction?.Action?.Name ?? "nothing";

    public static Agent AgentOf(NetworkEntity root) => root != null ? root.GetComponentInChildren<Agent>() : null;

    // Stuns it for at least this long, if it's a kind that can be stunned and still alive. Already down, it stays down
    // that much longer rather than falling again.
    public static bool Hit(NetworkEntity root, float seconds)
    {
        var agent = AgentOf(root);
        if (agent == null || seconds <= 0f || root.IsBeingDestroyed) return false;
        var health = root.GetComponentInChildren<HealthObject>();
        if (health != null && health.Health <= 0f) return false;
        if (Hold(root, seconds)) return true;
        switch (agent)
        {
            case Turabada t: t.Stun(1f); break;
            case Babu x: x.Stun(1f); break;
            case GreaterGotera g: g.Stun(1f); break;
            case Gotera g: g.Stun(1f); break;
            case Dragonfly d: d.Stun(1f); break;
            default: return false;
        }
        float now = Time.time;
        float natural = 0f;
        if (agent.ActiveAction is BasicActiveAction<Agent> action && !action.IsFinished)
        {
            Actions[root.Identifier] = action;
            natural = action.EditorDuration;
            if (natural < seconds && Lengthen(action, agent, seconds)) natural = seconds;
        }
        else Actions.Remove(root.Identifier);
        Until[root.Identifier] = now + Mathf.Max(natural, seconds);
        if (Config.Debug) Core.Log.Msg($"Stunned {root.SafeName} for {Mathf.Max(natural, seconds):F1} s.");
        return true;
    }

    // Keeps a creature that's down now down for at least this long from now. False if it isn't down (or the game's
    // timer can't be moved), so the caller can stun it afresh.
    public static bool Hold(NetworkEntity root, float seconds)
    {
        if (root == null) return false;
        var agent = AgentOf(root);
        if (!Actions.TryGetValue(root.Identifier, out var held))
        {
            // Knocked over some other way: the game's own regain-control action is its being down.
            if (Down(agent) is not { } own) return false;
            Actions[root.Identifier] = held = own;
            Until[root.Identifier] = Time.time;
        }
        if (agent == null || !ReferenceEquals(agent.ActiveAction, held) || held.IsFinished || held is not BasicActiveAction<Agent> action)
        {
            Actions.Remove(root.Identifier);
            return false;
        }
        float now = Time.time;
        float until = Until.TryGetValue(root.Identifier, out float was) ? was : now;
        if (until - now >= seconds) return true;
        if (!Lengthen(action, agent, seconds)) return false;
        Until[root.Identifier] = now + seconds;
        return true;
    }

    // Moves the stun's end to this long from now. Its own SetDuration counts from the action's start but schedules from
    // now, so it's given what makes the two agree.
    private static bool Lengthen(BasicActiveAction<Agent> action, Agent agent, float seconds)
    {
        if (FinishEntry == null || SetDuration == null || CancelEntry == null) return false;
        try
        {
            var args = new[] { FinishEntry.GetValue(action) };
            if (args[0] != null) CancelEntry.Invoke(null, args);
            FinishEntry.SetValue(action, null);
            SetDuration.Invoke(action, new object[] { seconds - agent.ActionDuration });
            return true;
        }
        catch (Exception e)
        {
            Core.Log.Warning($"Couldn't lengthen a stun: {e.InnerException?.Message ?? e.Message}");
            return false;
        }
    }

    // Alta.Timing.Timeline.Cancel(ref IEntry), found by name so the build needs no reference to its assembly.
    private static MethodInfo FindCancel()
    {
        var timeline = AccessTools.TypeByName("Alta.Timing.Timeline");
        if (timeline == null) return null;
        foreach (var m in timeline.GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            if (m.Name != "Cancel") continue;
            var p = m.GetParameters();
            if (p.Length == 1 && p[0].ParameterType.IsByRef) return m;
        }
        return null;
    }

    // Down: stunned by Mjolnir, or knocked over any other way and not up yet.
    public static bool Stunned(NetworkEntity root) =>
        root != null && ((Until.TryGetValue(root.Identifier, out float until) && Time.time < until) || Down(AgentOf(root)) != null);

    // The action of a creature that's down and getting its footing back (a stun is one), if that's what it's doing.
    private static BasicActiveAction<Agent> Down(Agent agent) =>
        agent != null && agent.ActiveAction is ActiveRegainControl a && !a.IsFinished ? a : null;

    public static void Tick()
    {
        if (Until.Count == 0 || Time.time < _nextPrune) return;
        _nextPrune = Time.time + PruneSeconds;
        Old.Clear();
        foreach (var pair in Until)
            if (Time.time >= pair.Value) Old.Add(pair.Key);
        foreach (var id in Old)
        {
            Until.Remove(id);
            Actions.Remove(id);
        }
        Old.Clear();
    }
}
