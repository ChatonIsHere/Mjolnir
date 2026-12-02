using System;
using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// The tassel: a Rope Clump touched to the end of a held bound hammer's handle, away from the head, ties on (short and
// medium handles). The owner's game shows the game's own snap line as the rope comes near (TasselHint). Also tells
// every game which hammers are bound and how (Wire State), on change and every StateSeconds.
internal static class Tassel
{
    private const float StateSeconds = 10f;
    private const string RopeName = "Rope Clump";

    private static float _nextStates, _nextTie;
    private static uint _ropePrefab;

    public static bool Fits(Bound b) => b.Recipe.Handle.Length != HandleLength.Long;

    public static bool IsTrueMjolnir(Bound b) =>
        b.Tassel && b.Recipe.Head.Prefab == 43146 && b.Recipe.Handle.Prefab == Metals.MjolnirHandle
        && string.Equals(b.Metal, "Mythril", StringComparison.OrdinalIgnoreCase);

    public static HammerFlags Of(Bound b) =>
        (b.Tassel ? HammerFlags.Tassel : HammerFlags.None) | (IsTrueMjolnir(b) ? HammerFlags.TrueMjolnir : HammerFlags.None)
        | (b.Axe != null ? HammerFlags.Axe : HammerFlags.None) | (b.Stormbreaker ? HammerFlags.Stormbreaker : HammerFlags.None);

    public static void Send(Bound b)
    {
        if (b.Entity == null || b.Trial) return;
        uint flags = (uint)Of(b);
        foreach (var p in Player.AllPlayers)
            if (p is Player player && player.UserInfo != null)
                Wire.Send(player, WireKind.State, b.Entity.Identifier, true,
                    level: player.UserInfo.Identifier == b.Owner ? flags | (uint)HammerFlags.Yours : flags);
    }

    public static void Unsent(Bound b)
    {
        if (b.Entity != null && !b.Trial) Wire.SendToAll(WireKind.State, b.Entity.Identifier, false);
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now >= _nextStates)
        {
            _nextStates = now + StateSeconds;
            foreach (var b in Hammers.All) Send(b);
        }
        if (now < _nextTie) return;
        _nextTie = now + 0.2f;
        foreach (var b in Hammers.All)
            if (!b.Tassel && !b.Trial && Fits(b) && b.Grip != null) TryTie(b);
    }

    // The owner holding it in one hand and a Rope Clump in the other, touching its handle.
    private static void TryTie(Bound b)
    {
        PlayerController pc = null;
        foreach (var interactor in b.Pickup.Interactors)
        {
            var who = interactor?.Controller?.PlayerController;
            if (who?.NetworkPlayer?.UserInfo != null && who.NetworkPlayer.UserInfo.Identifier == b.Owner)
            {
                pc = who;
                break;
            }
        }
        if (pc == null) return;
        foreach (var hand in new[] { pc.LeftController, pc.RightController })
        {
            if (hand?.Interactor?.InteractingWith is not Pickup held) continue;
            var top = held.CraftingPart?.GetTopLevel()?.Pickup ?? held;
            if (top == b.Pickup || top.Entity == null || top.Entity.name.IndexOf(RopeName, StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (!Recipes.Parts(b.Pickup, b.Recipe, out var head, out var handle)) return;
            var end = Recipes.Pommel(head, handle, b.Grip);
            var rope = top.GetComponentInChildren<Collider>();
            var at = Recipes.Nearest(rope, end, top.transform.position);
            if ((at - end).sqrMagnitude > Recipes.TieMeters * Recipes.TieMeters) continue;
            top.ForceDrop(isForcingClient: true);
            top.Entity.SceneDestroy();
            b.Tassel = true;
            Store.Track(b);
            Store.Changed();
            Send(b);
            Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
            Core.Log.Msg($"{b.OwnerName} tied a tassel on their hammer{(IsTrueMjolnir(b) ? ": it's the true Mjolnir" : "")}.");
            return;
        }
    }

    // The binding has really ended: the tassel comes off as a Rope Clump beside the hammer.
    public static void Untie(Bound b)
    {
        if (!b.Tassel) return;
        b.Tassel = false;
        try
        {
            uint prefab = RopePrefab();
            if (prefab == 0 || b.Entity == null) return;
            var at = b.Entity.transform.position + Vector3.up * 0.2f;
            SpawnHelper.Spawn(prefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
        }
        catch (Exception e)
        {
            Core.Log.Warning($"Couldn't drop {b.OwnerName}'s tassel: {e.Message}");
        }
    }

    private static uint RopePrefab()
    {
        if (_ropePrefab != 0) return _ropePrefab;
        foreach (var p in PrefabManager.AllPrefabs)
            if (p?.Entity != null && p.Entity.name == RopeName)
                return _ropePrefab = p.Hash;
        Core.Log.Warning("No Rope Clump prefab found: a tassel can't come off as one.");
        return 0;
    }
}
