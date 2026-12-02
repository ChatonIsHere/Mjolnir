using System;
using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// The tassel: a Rope Clump held to the end of a held bound hammer's handle, away from the head, and let go of there ties
// on (short and medium handles), as the game's own attachments do. The owner's game shows the game's own snap line while
// the rope is there (TasselHint). Also tells every game which hammers are bound and how (Wire State), on change and every
// StateSeconds.
internal static class Tassel
{
    private const float StateSeconds = 10f;
    // Let go of within this long of being at the handle's end (s), it ties on: it starts to fall as the hand opens.
    private const float LetGoSeconds = 0.4f;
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
                    level: player.UserInfo.Identifier == b.Owner ? flags | (uint)HammerFlags.Yours | Rider(player) : flags);
    }

    private static uint Rider(Player owner) =>
        Skill.OwnsSlot(owner, Skill.FlightSlot) || Odin.IsOn(owner) ? (uint)HammerFlags.Rider : 0u;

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
        _nextTie = now + 0.1f;
        foreach (var b in Hammers.All)
        {
            if (b.Tassel || b.Trial || !Fits(b)) b.TieRope = null;
            else if (b.TieRope != null && !b.TieRope.IsInteractedWith) LetGo(b, now);
            else if (b.Grip != null) Near(b, now);
        }
    }

    // The rope it was held to has been let go of: tied on if that was just now, at the handle's end.
    private static void LetGo(Bound b, float now)
    {
        var rope = b.TieRope;
        b.TieRope = null;
        if (rope == null || rope.Entity == null || rope.Entity.IsBeingDestroyed || now - b.TieSeen > LetGoSeconds) return;
        rope.Entity.SceneDestroy();
        b.Tassel = true;
        Store.Track(b);
        Store.Changed();
        Send(b);
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        Core.Log.Msg($"{b.OwnerName} tied a tassel on their hammer{(IsTrueMjolnir(b) ? ": it's the true Mjolnir" : "")}.");
    }

    // The owner holding it in one hand and a Rope Clump in the other, at its handle's end: noted, to tie on when let go.
    private static void Near(Bound b, float now)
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
            b.TieRope = top;
            b.TieSeen = now;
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
