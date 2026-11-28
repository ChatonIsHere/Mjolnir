using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Mjolnir;

// Calling the hammer back, read on the server from each player's synced hands: an empty hand held out, gripping,
// for half a second. Letting go before it arrives drops it where it is.
internal static class Recall
{
    private sealed class State
    {
        public Controller Hand;
        public float Since = -1f;
        public bool Latched;
        public bool Waiting;
        // A command holds the hand out until then.
        public float ForcedUntil;
    }

    private static readonly Dictionary<int, State> States = new();
    private static readonly AccessTools.FieldRef<HandGestureController, float> GripAxis =
        AccessTools.FieldRefAccess<HandGestureController, float>("gripAxis");
    private static readonly AccessTools.FieldRef<HandGestureController, bool> FreeMode =
        AccessTools.FieldRefAccess<HandGestureController, bool>("isFreeGestureMode");
    private static readonly AccessTools.FieldRef<HandGestureController, float[]> Fingers =
        AccessTools.FieldRefAccess<HandGestureController, float[]>("skeletonInput");

    public static int Count => States.Count;

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) States.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            if (Hammers.OfOwner(id) == null && Store.Of(id) == null)
            {
                States.Remove(id);
                continue;
            }
            Check(player, id);
        }
    }

    private static void Check(Player player, int id)
    {
        if (!States.TryGetValue(id, out var s))
        {
            s = new State();
            States[id] = s;
        }
        var pc = player.PlayerController;
        bool able = pc != null && pc.IsAlive && Skill.Has(player);
        // Once called, it keeps coming while that hand still grips; the arm can come down.
        bool forced = Time.time < s.ForcedUntil;
        var hand = !able ? null : forced || (s.Latched && Holding(s.Hand)) ? s.Hand : Calling(pc);
        if (hand == null || (s.Hand != null && hand != s.Hand))
        {
            if (s.Latched) Released(id);
            s.Hand = null;
            s.Since = -1f;
            s.Latched = false;
            s.Waiting = false;
            if (hand == null) return;
        }
        float now = Time.time;
        if (s.Since < 0f)
        {
            s.Hand = hand;
            s.Since = now;
        }
        if (!s.Latched && now - s.Since >= Config.RecallHoldSeconds)
        {
            s.Latched = true;
            Trigger(player, id, hand, s);
        }
        else if (s.Latched && s.Waiting && Hammers.OfOwner(id) is { } b)
        {
            // The chunk it was in has loaded and the hammer was found again.
            s.Waiting = false;
            Flight.Recall(b, player, hand, farAway: true);
        }
    }

    // A command or test can call the hammer as if the hand were held out.
    public static bool Trigger(Player player, Controller hand, float holdSeconds = 30f)
    {
        int id = player.UserInfo.Identifier;
        if (!States.TryGetValue(id, out var s)) States[id] = s = new State();
        s.Hand = hand;
        s.Since = Time.time - Config.RecallHoldSeconds;
        s.Latched = true;
        s.ForcedUntil = Time.time + holdSeconds;
        return Trigger(player, id, hand, s);
    }

    private static bool Trigger(Player player, int id, Controller hand, State s)
    {
        var b = Hammers.OfOwner(id);
        if (b == null)
        {
            if (Store.Of(id) == null) return false;
            s.Waiting = true;
            Store.LoadChunkOf(id);
            return true;
        }
        if (b.Mode == Mode.Returning && b.Caller == player) return true;
        Flight.Recall(b, player, hand);
        return true;
    }

    private static void Released(int id)
    {
        if (Hammers.OfOwner(id) is { } b) Flight.CancelRecall(b);
    }

    // The hand that's calling, or null: empty, gripping, held out from the body.
    private static Controller Calling(PlayerController pc)
    {
        var head = pc.Head.position;
        if (Calls(pc.RightController, head)) return pc.RightController;
        if (Calls(pc.LeftController, head)) return pc.LeftController;
        return null;
    }

    private static bool Holding(Controller c) =>
        c != null && c.Interactor != null && !c.Interactor.IsInteracting && Grip(c) >= Config.RecallGrip * 0.8f;

    private static bool Calls(Controller c, Vector3 head)
    {
        if (c == null || c.Interactor == null || c.Interactor.IsInteracting) return false;
        if (Grip(c) < Config.RecallGrip) return false;
        var hand = c.transform.position;
        var out_ = hand - head;
        float sideways = new Vector2(out_.x, out_.z).magnitude;
        return sideways >= Config.RecallReach && head.y - hand.y <= Config.RecallMaxDrop;
    }

    // How far the grip is squeezed, 0 to 1: the grip axis, or with finger tracking the middle, ring and little fingers.
    public static float Grip(Controller c)
    {
        var g = c.GetControllerExtension<HandGestureController>();
        if (g == null) return 0f;
        if (FreeMode(g))
        {
            var f = Fingers(g);
            return f == null || f.Length < 5 ? 0f : (f[2] + f[3] + f[4]) / 3f;
        }
        return GripAxis(g);
    }
}
