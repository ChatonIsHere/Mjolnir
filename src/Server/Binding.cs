using System.Collections.Generic;
using UnityEngine;

namespace Mjolnir;

// Binding a hammer: with Mjolnir owned and a valid hammer in hand, charge Heartcall (hold the hammer to your heart),
// then raise it above your head quickly. Read on the server from the player's Heartcall input and synced hands.
internal static class Binding
{
    private const float CheckInterval = 0.1f;

    private sealed class State
    {
        public Pickup Hammer;
        // When Heartcall was first seen charged on this hammer; 0 when it isn't.
        public float ChargedAt;
    }

    private static readonly Dictionary<int, State> States = new();
    private static float _next;

    public static int Count => States.Count;

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) States.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _next) return;
        _next = now + CheckInterval;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            var pc = player.PlayerController;
            if (pc == null || !pc.IsAlive || !Skill.Owns(player))
            {
                States.Remove(id);
                continue;
            }
            Check(player, id, pc, pc.RightController, now);
            Check(player, id, pc, pc.LeftController, now);
        }
    }

    private static void Check(Player player, int id, PlayerController pc, Controller hand, float now)
    {
        if (hand?.Interactor?.InteractingWith is not Pickup held) return;
        var hammer = held.CraftingPart?.GetTopLevel()?.Pickup ?? held;
        if (Recipes.Match(hammer) == null) return;
        if (Hammers.Of(hammer) is { Trial: false } bound && bound.Owner == id) return;
        var input = HeartcallInput(player, hammer);
        if (!States.TryGetValue(id, out var s))
        {
            if (input == null || !input.IsActive) return;
            States[id] = s = new State();
        }
        if (s.Hammer != hammer)
        {
            s.Hammer = hammer;
            s.ChargedAt = 0f;
        }
        if (input == null || !input.IsActive)
        {
            s.ChargedAt = 0f;
            return;
        }
        if (s.ChargedAt == 0f)
        {
            s.ChargedAt = now;
            if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username} charged Heartcall; raise the hammer within {Config.BindRaiseSeconds:F0} s.");
        }
        if (now - s.ChargedAt > Config.BindRaiseSeconds) return;
        if (hand.transform.position.y < pc.Head.position.y + Config.BindAboveHead) return;

        // Raised to the sky in time: bound. The Heartcall charge is spent on it.
        input.Reset(isCallingEvent: true);
        States.Remove(id);
        var b = Hammers.Bind(id, player.UserInfo.Username, hammer, Recipes.Match(hammer), trial: false);
        Hits.Celebrate(player);
        Wire.SendToAll(WireKind.Bound, b.Entity.Identifier, true);
        Core.Log.Msg($"{player.UserInfo.Username} bound a hammer.");
    }

    // The player's Heartcall input on that hammer, if they have Heartcall.
    private static ISkillInputMethod HeartcallInput(Player player, Pickup hammer)
    {
        var helper = player.GetComponent<PlayerToolBasedSkillHelper>();
        if (helper == null || !helper.HeldInteractables.TryGetValue(hammer, out var handler)) return null;
        foreach (var pair in handler.SkillsToInputs)
            if (pair.Key.Skill is HeartCall) return pair.Value;
        return null;
    }
}
