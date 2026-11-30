using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Mjolnir;

// Calling the hammer back, read on the server from each player's synced hands: an empty hand held out, gripping,
// for half a second. Letting go before it arrives drops it where it is. A quick flick of a gripping hand in the first
// half second of the grip, anywhere (held out or not), hovers the hammer or sends it off instead.
internal static class Recall
{
    private sealed class State
    {
        public Controller Hand;
        // When the grip started, and since when the hand has been held out with it (-1: not held out).
        public float Since = -1f;
        public float OutSince = -1f;
        public bool Latched;
        public bool Waiting;
        // A command holds the hand out until then.
        public float ForcedUntil;
        // The hand, relative to the head, over the last moment: a quick move in the first half second is a flick.
        public readonly Vector3[] Trail = new Vector3[16];
        public readonly float[] TrailTime = new float[16];
        public int TrailNext, TrailCount;
        // A flick was made on this grip, so it doesn't also call the hammer.
        public bool Flicked;
        // Which hands the client says hold something (1 left, 2 right).
        public uint Busy;
        // When they last held their own hammer: no gestures while they hold it, nor just after it leaves their hand.
        public float LastHeldAt = -10f;
        // The gripping hand relative to the head last check, for how fast it's moving (guiding).
        public Vector3 LastRel;
        public float LastRelAt = -1f;
    }

    private const float AfterHoldSeconds = 0.5f;

    private static readonly Dictionary<int, State> States = new();
    private static readonly AccessTools.FieldRef<HandGestureController, float> GripAxis =
        AccessTools.FieldRefAccess<HandGestureController, float>("gripAxis");
    private static readonly AccessTools.FieldRef<HandGestureController, bool> FreeMode =
        AccessTools.FieldRefAccess<HandGestureController, bool>("isFreeGestureMode");
    private static readonly AccessTools.FieldRef<HandGestureController, float[]> Fingers =
        AccessTools.FieldRefAccess<HandGestureController, float[]>("skeletonInput");

    public static int Count => States.Count;

    // Which hands each player's client says hold something, while any do.
    private static readonly Dictionary<int, uint> BusyHands = new();

    public static void Start() => Wire.FromClient += (player, m) =>
    {
        if ((WireKind)m.Kind != WireKind.HandsBusy || player?.UserInfo == null) return;
        uint busy = m.Entity & 3u;
        if (Config.Debug) Core.Log.Msg($"{player.UserInfo.Username}'s client says busy hands: {(busy == 0 ? "none" : busy == 1 ? "left" : busy == 2 ? "right" : "both")}.");
        if (busy == 0) BusyHands.Remove(player.UserInfo.Identifier);
        else BusyHands[player.UserInfo.Identifier] = busy;
    };

    // Up and about: not dead, a spirit, downed, or in the character screen.
    public static bool Playing(Player player) =>
        player?.StateManager?.CurrentStateType is Alta.PlayerStates.PlayerStateType.Playing or Alta.PlayerStates.PlayerStateType.Combat;

    public static void Left(Player player)
    {
        if (player?.UserInfo == null) return;
        States.Remove(player.UserInfo.Identifier);
        BusyHands.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            if (Hammers.OfOwner(id) == null && Store.Of(id) == null && !Odin.IsOn(id))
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
        s.Busy = BusyHands.TryGetValue(id, out uint busy) ? busy : 0u;
        bool able = pc != null && pc.IsAlive && Playing(player) && (Skill.Has(player) || Odin.IsOn(id));
        if (pc != null && Hammers.OfOwner(id) is { } own && Weight.HeldBy(own, id)) s.LastHeldAt = Time.time;
        if (Time.time - s.LastHeldAt < AfterHoldSeconds) able = false;
        bool forced = Time.time < s.ForcedUntil;
        // Once it grips, that hand is followed while it grips, wherever it goes.
        var hand = !able ? null : forced || (s.Hand != null && Holding(s.Hand, pc, s)) ? s.Hand : Gripping(pc, s);
        if (hand == null || (s.Hand != null && hand != s.Hand))
        {
            if (s.Latched && !s.Flicked) Released(id);
            s.Hand = null;
            s.Since = -1f;
            s.OutSince = -1f;
            s.Latched = false;
            s.Waiting = false;
            s.Flicked = false;
            s.TrailCount = 0;
            if (hand == null) return;
        }
        float now = Time.time;
        if (s.Since < 0f)
        {
            s.Hand = hand;
            s.Since = now;
        }
        if (!s.Latched && !forced && now - s.Since <= Config.RecallHoldSeconds && Flick(player, id, pc, hand, s, now)) return;
        // A deliberate sweep of the held-out hand guides a hovering or returning hammer that way; the call waits until
        // the hand is still.
        if (!forced && Guide(player, id, pc, hand, s, now)) s.OutSince = now;
        if (!Out(hand, pc.Head.position)) s.OutSince = -1f;
        else if (s.OutSince < 0f) s.OutSince = now;
        if (!s.Latched && s.OutSince >= 0f && now - s.Since >= Config.RecallHoldSeconds && now - s.OutSince >= Config.RecallHoldSeconds)
        {
            s.Latched = true;
            Trigger(player, id, hand, s);
        }
        else if (s.Latched && s.Waiting && !Odin.IsOn(id) && Hammers.OfOwner(id) is { } b)
        {
            // The chunk it was in has loaded and the hammer was found again.
            s.Waiting = false;
            Flight.Recall(b, player, hand);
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
        // In Odin mode the call goes to whichever hammer the arm points at, and their own stays put unless it's that one.
        if (Odin.IsOn(id))
        {
            if (player.PlayerController == null || Odin.Aimed(player.PlayerController, hand) is not { } aimed) return false;
            if (aimed.Mode == Mode.Returning && aimed.Caller == player) return true;
            if (Flight.Recall(aimed, player, hand)) Odin.Used(player, aimed);
            return true;
        }
        var b = Hammers.OfOwner(id);
        if (b == null)
        {
            if (Store.Of(id) == null) return false;
            s.Waiting = true;
            Store.LoadChunkOf(id);
            return true;
        }
        if (b.Mode == Mode.Returning && b.Caller == player) return true;
        // The trigger held while calling a hovering Stormbreaker opens the Bifrost instead (charged, open sky, in sight);
        // otherwise it's an ordinary call.
        if (b.Stormbreaker && b.TriggerHeld && Bifrost.Try(b, player)) return true;
        Flight.Recall(b, player, hand);
        return true;
    }

    // A quick move of the gripping hand in the first half second: up hovers the hammer, any other way sends it off.
    private static bool Flick(Player player, int id, PlayerController pc, Controller hand, State s, float now)
    {
        var rel = hand.transform.position - pc.Head.position;
        s.Trail[s.TrailNext] = rel;
        s.TrailTime[s.TrailNext] = now;
        s.TrailNext = (s.TrailNext + 1) % s.Trail.Length;
        if (s.TrailCount < s.Trail.Length) s.TrailCount++;
        // The oldest sample still inside the flick window.
        Vector3 from = rel;
        for (int i = 1; i <= s.TrailCount; i++)
        {
            int k = (s.TrailNext - i + s.Trail.Length) % s.Trail.Length;
            if (now - s.TrailTime[k] > Config.FlickSeconds) break;
            from = s.Trail[k];
        }
        var move = rel - from;
        if (move.magnitude < Config.FlickMeters) return false;
        s.Latched = true;
        s.Flicked = true;
        if ((Odin.IsOn(id) ? Odin.Current(id) : Hammers.OfOwner(id)) is not { } b) return true;
        var way = move.normalized;
        // Nearly straight up hovers; up and to the side is a dash that way.
        if (way.y > 0.92f) Flight.Hover(b, player);
        else Flight.Dash(b, player, way);
        return true;
    }

    // The held-out hand's speed: between GuideMinSpeed and a flick's, the hammer it's steering moves with it.
    private static bool Guide(Player player, int id, PlayerController pc, Controller hand, State s, float now)
    {
        var rel = hand.transform.position - pc.Head.position;
        float dt = now - s.LastRelAt;
        var last = s.LastRel;
        s.LastRel = rel;
        s.LastRelAt = now;
        if (dt <= 0f || dt > 0.2f || s.Flicked) return false;
        var velocity = (rel - last) / dt;
        float speed = velocity.magnitude;
        if (speed < Config.GuideMinSpeed || speed > Config.FlickMeters / Config.FlickSeconds) return false;
        if ((Odin.IsOn(id) ? Odin.Current(id) : Hammers.OfOwner(id)) is not { } b) return false;
        if (!(b.Mode == Mode.Hover || (b.Mode == Mode.Returning && b.Caller == player))) return false;
        Flight.Guide(b, velocity);
        return true;
    }

    // The calling hand let go before it arrived: whatever it called drops where it is.
    private static void Released(int id)
    {
        foreach (var b in Hammers.Snapshot())
            if (b.Mode == Mode.Returning && b.Caller?.UserInfo != null && b.Caller.UserInfo.Identifier == id) Flight.CancelRecall(b);
    }

    // An empty gripping hand, or null; one held out first, as that one may be calling.
    private static Controller Gripping(PlayerController pc, State s)
    {
        var head = pc.Head.position;
        Controller r = pc.RightController, l = pc.LeftController;
        bool rg = Grips(r, pc, s), lg = Grips(l, pc, s);
        if (rg && Out(r, head)) return r;
        if (lg && Out(l, head)) return l;
        return rg ? r : lg ? l : null;
    }

    private static bool Holding(Controller c, PlayerController pc, State s) => Empty(c, pc, s) && Grip(c) >= Config.RecallGrip * 0.8f;

    private static bool Grips(Controller c, PlayerController pc, State s) => Empty(c, pc, s) && Grip(c) >= Config.RecallGrip;

    // Holding nothing the server knows of, and nothing the client says it holds.
    private static bool Empty(Controller c, PlayerController pc, State s) =>
        c != null && c.Interactor != null && !c.Interactor.IsInteracting
        && (s.Busy & (c == pc.LeftController ? 1u : c == pc.RightController ? 2u : 0u)) == 0;

    // Held out from the body, at least RecallReach sideways and not dropped below the head by more than RecallMaxDrop.
    private static bool Out(Controller c, Vector3 head)
    {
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
