using System;
using System.Collections.Generic;
using Alta.Crafting;
using UnityEngine;

namespace Mjolnir;

// Hofund, Heimdall's sword: a gold great sword blade (Great Sword Blade, Thick Great Sword Blade or Large Longsword
// Blade), on whatever guard and handle. A worthy player (the Mjolnir skill) who holds it straight up over their head
// for a moment opens the Bifrost: the Heimdall mod's, which takes everyone and everything near them up to its bridge (it closes by itself
// once nobody's on it). Server only: the server sees the hands and what they hold.
internal static class Hofund
{
    private static readonly uint[] Blades = { 63886, 25802, 56124 };
    // How long it's held up; how far the hand is over the head; how upright the blade (dot with up); the least time
    // between raises.
    private const float RaiseSeconds = 1.5f, AboveHead = 0.1f, Upright = 0.8f, AgainSeconds = 5f, CheckSeconds = 0.1f;
    private static readonly Dictionary<int, State> States = new();
    private static readonly List<CraftingPart> Parts = new();
    private static float _nextCheck;

    private sealed class State
    {
        // What each hand last held (top level), and its gold great blade if it's Hofund.
        public Pickup Right, Left;
        public CraftingPart RightBlade, LeftBlade;
        public float RaisedSince = -1f, LastAt = -100f;
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) States.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _nextCheck) return;
        _nextCheck = now + CheckSeconds;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            var pc = player.PlayerController;
            int id = player.UserInfo.Identifier;
            CraftingPart blade = null;
            var hand = pc == null || !pc.IsAlive || !Recall.Playing(player) ? null : HandOn(pc, out blade, id);
            if (hand == null)
            {
                if (States.TryGetValue(id, out var idle)) idle.RaisedSince = -1f;
                continue;
            }
            var s = States[id];
            if (!Raised(pc, hand, blade))
            {
                s.RaisedSince = -1f;
                continue;
            }
            if (s.RaisedSince < 0f) s.RaisedSince = now;
            if (now - s.RaisedSince < RaiseSeconds || now - s.LastAt < AgainSeconds) continue;
            s.RaisedSince = -1f;
            Raise(player, s);
        }
    }

    // The hand holding Hofund, and its blade; null if neither does.
    private static Controller HandOn(PlayerController pc, out CraftingPart blade, int id)
    {
        if (!States.TryGetValue(id, out var s))
        {
            s = new State();
            States[id] = s;
        }
        blade = BladeIn(pc.RightController, ref s.Right, ref s.RightBlade);
        if (blade != null) return pc.RightController;
        blade = BladeIn(pc.LeftController, ref s.Left, ref s.LeftBlade);
        return blade != null ? pc.LeftController : null;
    }

    // Hofund's blade if this hand holds it (looked for again only when what it holds changes).
    private static CraftingPart BladeIn(Controller hand, ref Pickup held, ref CraftingPart blade)
    {
        var p = hand?.Interactor?.InteractingWith as Pickup;
        var top = p == null ? null : p.CraftingPart?.GetTopLevel()?.Pickup ?? p;
        if (top != held)
        {
            held = top;
            blade = top == null ? null : BladeOf(top);
        }
        return blade;
    }

    // Straight up over the head: the hand above it, the blade pointing up from the hand.
    private static bool Raised(PlayerController pc, Controller hand, CraftingPart blade)
    {
        var at = hand.transform.position;
        if (at.y < pc.Head.position.y + AboveHead) return false;
        var tip = Recipes.Grip(blade)?.bounds.center ?? blade.transform.position;
        var up = tip - at;
        return up.sqrMagnitude > 0.01f && Vector3.Dot(up.normalized, Vector3.up) >= Upright;
    }

    // How Hofund is held now, for the console.
    public static string Pose(Player player)
    {
        var pc = player.PlayerController;
        CraftingPart blade = null;
        var hand = pc == null ? null : HandOn(pc, out blade, player.UserInfo.Identifier);
        if (hand == null) return $"{player.UserInfo.Username} isn't holding Hofund.";
        var at = hand.transform.position;
        var tip = Recipes.Grip(blade)?.bounds.center ?? blade.transform.position;
        return $"Hand {at.y - pc.Head.position.y:F2} m over the head (needs {AboveHead}), blade {Vector3.Dot((tip - at).normalized, Vector3.up):F2} upright"
            + $" (needs {Upright}), {(Raised(pc, hand, blade) ? "raised" : "not raised")}.";
    }

    // Raised long enough (or from the console): open the Bifrost on them.
    public static string Raise(Player player)
    {
        var pc = player.PlayerController;
        int id = player.UserInfo.Identifier;
        if (pc == null || HandOn(pc, out _, id) == null) return $"{player.UserInfo.Username} isn't holding Hofund.";
        return Raise(player, States[id]);
    }

    private static string Raise(Player player, State s)
    {
        string name = player.UserInfo.Username;
        if (!Skill.Has(player))
        {
            Core.Log.Msg($"{name} raised Hofund, but isn't worthy (no Mjolnir skill).");
            return $"{name} isn't worthy.";
        }
        s.LastAt = Time.time;
        HeimdallMod.Run($"heimdall bifrost {HeimdallMod.Quote(name)}", why =>
            Core.Log.Msg($"Hofund: the Bifrost didn't open for {name} ({why}). It needs the Heimdall mod on the server."));
        Core.Log.Msg($"{name} raised Hofund: the Bifrost opens.");
        return $"{name} raised Hofund: the Bifrost opens.";
    }

    // A gold great sword blade anywhere in the item (a handle's children include what's joined on).
    private static CraftingPart BladeOf(Pickup top)
    {
        Parts.Clear();
        top.GetComponentsInChildren(Parts);
        CraftingPart found = null;
        foreach (var part in Parts)
        {
            var prefab = part.Entity?.Prefab;
            if (prefab == null || Array.IndexOf(Blades, prefab.Hash) < 0) continue;
            if (string.Equals(part.GetComponent<PhysicalMaterialPart>()?.PhysicalMaterial?.name, "Gold", StringComparison.OrdinalIgnoreCase))
                found = part;
        }
        Parts.Clear();
        return found;
    }
}
