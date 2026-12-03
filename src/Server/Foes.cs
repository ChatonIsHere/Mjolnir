using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// Who is fighting whom, so a hammer only homes on a player once there's a fight: its owner (or thrower) has hit them,
// or they've hit its owner, within CombatSeconds. Every tool hit between players reaches the server (the victim's own
// game reports it), so Hits marks them all; a hammer's blasts and sweeps mark theirs.
internal static class Foes
{
    private const float PruneSeconds = 15f;
    private static readonly Dictionary<long, float> Last = new();
    private static readonly List<long> Old = new();
    private static float _nextPrune;

    public static int Count => Last.Count;

    private static long Key(int attacker, int victim) => ((long)attacker << 32) | (uint)victim;

    public static void Mark(int attacker, int victim)
    {
        if (attacker <= 0 || victim <= 0 || attacker == victim) return;
        Last[Key(attacker, victim)] = Time.time;
    }

    // A hammer's own hit on a player (its blast, its sweep).
    public static void Hurt(Bound b, HealthObject health)
    {
        if (health is PlayerHealth ph && ph.Player?.NetworkPlayer?.UserInfo is { } victim)
            Mark(b.Thrower?.UserInfo?.Identifier ?? b.Owner, victim.Identifier);
    }

    // Can this hammer go after this player, as PlayerTargets says?
    public static bool Targetable(Bound b, Player player) => Config.PlayerTargets switch
    {
        PlayerTargets.Always => true,
        PlayerTargets.Combat => player.StateManager?.CurrentStateType == Alta.PlayerStates.PlayerStateType.Combat,
        _ => Of(b, player.UserInfo.Identifier),
    };

    // Area hits (blasts, sweeps, Thunderclaps) leave out players this hammer may not go after: its own people, and
    // anyone PvP or PlayerTargets rules out.
    public static bool Shielded(Bound b, HealthObject health) =>
        health is PlayerHealth ph && (ph.Player?.NetworkPlayer is not { UserInfo: { } victim } player || !Targets.Pvp
            || b.Spares(victim.Identifier) || !Targetable(b, player));

    // Has its owner or thrower been in a fight with this player lately?
    public static bool Of(Bound b, int player) =>
        Fighting(b.Owner, player) || (b.Thrower?.UserInfo is { } thrower && Fighting(thrower.Identifier, player));

    private static bool Fighting(int a, int b) => Recent(Key(a, b)) || Recent(Key(b, a));

    private static bool Recent(long key) => Last.TryGetValue(key, out float at) && Time.time - at <= Config.CombatSeconds;

    public static void Tick()
    {
        if (Last.Count == 0 || Time.time < _nextPrune) return;
        _nextPrune = Time.time + PruneSeconds;
        Forget(key => Time.time - Last[key] > Config.CombatSeconds);
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo == null) return;
        long id = player.UserInfo.Identifier;
        Forget(key => key >> 32 == id || (uint)key == (uint)id);
    }

    private static void Forget(System.Func<long, bool> gone)
    {
        Old.Clear();
        foreach (var key in Last.Keys)
            if (gone(key)) Old.Add(key);
        foreach (var key in Old) Last.Remove(key);
        Old.Clear();
    }
}
