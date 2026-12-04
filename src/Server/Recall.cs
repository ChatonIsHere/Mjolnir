using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Runeforged;

// Calling a weapon back, read on the server from each player's synced hands: an empty hand held out, gripping,
// for half a second, calls the weapon attuned to that hand. "Held out" is measured against the player's own arm: the furthest they've reached, so short arms
// needn't stretch as far as long ones. Or, anywhere, a quick grip and let go, then grip and hold (RecallDoubleGrip).
// Letting go before it arrives drops it where it is. A quick flick of a gripping hand in the first
// half second of the grip, anywhere (held out or not), hovers the hammer or sends it off instead.
internal static class Recall
{
    private sealed class State
    {
        public int Id;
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
        // When each hand (by Hand) last held one of their own weapons: no gestures with that hand while it holds one,
        // nor just after it leaves the hand.
        public readonly float[] LastHeldAt = { -10f, -10f };
        // The furthest out (m, level with the head or near it) either hand has been seen: their arm's reach.
        public float Reach;
        // The last grip that ended without doing anything: which hand, how long it lasted and when it ended.
        public Controller PulseHand;
        public float PulseLength, PulseEnded = -10f;
        // This grip followed a quick one on the same hand: it calls wherever the hand is.
        public bool Double;
        // Since when an empty hand has gripped without calling (-1: it isn't), and the next time to say why.
        public float StuckSince = -1f, NextWhy;
    }

    // An empty hand gripping this long (s) without calling gets the reason logged, at most every WhySeconds.
    private const float WhyAfter = 2f, WhySeconds = 20f;

    private const float AfterHoldSeconds = 0.5f;
    // A quick grip is no longer than this, and the second must start this soon after it ends.
    private const float PulseSeconds = 0.5f, PulseGap = 0.5f;
    // An arm is learnt from reaches between these (a tracking glitch can't make calling impossible).
    private const float LeastReach = 0.25f, MostReach = 0.9f;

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

    // Players who turned calling with a double grip off for themselves (Wire Prefs).
    private static readonly HashSet<int> NoDoubleGrip = new();

    public static void Start() => Wire.FromClient += (player, m) =>
    {
        if ((WireKind)m.Kind == WireKind.Prefs && player?.UserInfo != null)
        {
            if ((m.Entity & 1u) != 0) NoDoubleGrip.Remove(player.UserInfo.Identifier);
            else NoDoubleGrip.Add(player.UserInfo.Identifier);
            Mining.Lodestone(player.UserInfo.Identifier, (m.Entity & 2u) != 0);
            return;
        }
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
        NoDoubleGrip.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            if (!Store.HasAny(id) && !Odin.IsOn(id))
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
            s = new State { Id = id };
            States[id] = s;
        }
        var pc = player.PlayerController;
        s.Busy = BusyHands.TryGetValue(id, out uint busy) ? busy : 0u;
        bool able = pc != null && pc.IsAlive && Playing(player);
        if (pc != null)
        {
            if (Hammers.Of(Hands.Top(pc.LeftController)) is { } inLeft && inLeft.Owner == id) s.LastHeldAt[(int)Hand.Left] = Time.time;
            if (Hammers.Of(Hands.Top(pc.RightController)) is { } inRight && inRight.Owner == id) s.LastHeldAt[(int)Hand.Right] = Time.time;
        }
        bool forced = Time.time < s.ForcedUntil;
        Explain(player, pc, s, id, able);
        if (pc != null)
        {
            Learn(s, pc.LeftController, pc.Head.position);
            Learn(s, pc.RightController, pc.Head.position);
        }
        // Once it grips, that hand is followed while it grips, wherever it goes.
        var hand = !able ? null : forced || (s.Hand != null && Holding(s.Hand, pc, s)) ? s.Hand : Gripping(pc, s);
        if (hand == null || (s.Hand != null && hand != s.Hand))
        {
            if (s.Latched && !s.Flicked) Released(id, s.Hand);
            // A grip that did nothing: it may be the first of a double grip.
            if (s.Since >= 0f && !s.Latched)
            {
                s.PulseHand = s.Hand;
                s.PulseLength = Time.time - s.Since;
                s.PulseEnded = Time.time;
            }
            s.Hand = null;
            s.Double = false;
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
            s.Double = Config.RecallDoubleGrip && !NoDoubleGrip.Contains(id) && s.PulseHand == hand && s.PulseLength <= PulseSeconds && now - s.PulseEnded <= PulseGap;
            s.PulseHand = null;
        }
        if (!s.Latched && !forced && now - s.Since <= Config.RecallHoldSeconds && Flick(player, id, pc, hand, s, now)) return;
        if (!s.Double && !Out(hand, pc.Head.position, s)) s.OutSince = -1f;
        else if (s.OutSince < 0f) s.OutSince = now;
        if (!s.Latched && s.OutSince >= 0f && now - s.Since >= Config.RecallHoldSeconds && now - s.OutSince >= Config.RecallHoldSeconds)
        {
            s.Latched = true;
            Trigger(player, id, hand, s);
        }
        else if (s.Latched && s.Waiting && !Odin.IsOn(id) && Hammers.Of(id, HandOf(pc, hand)) is { } b)
        {
            // The chunk it was in has loaded and the hammer was found again.
            s.Waiting = false;
            Flight.Recall(b, player, hand);
        }
        else if (s.Latched && s.Waiting && !Odin.IsOn(id) && Store.Of(id, HandOf(pc, hand)) is { IsWhole: true, Pickup: not null } whole)
        {
            s.Waiting = false;
            Fetch.Start(whole, player, hand);
        }
    }

    // An empty hand that grips and grips without calling: the log says why, so a call that did nothing can be traced.
    private static void Explain(Player player, PlayerController pc, State s, int id, bool able)
    {
        float now = Time.time;
        var hand = pc == null ? null : Squeezed(pc.RightController) ? pc.RightController : Squeezed(pc.LeftController) ? pc.LeftController : null;
        if (hand == null || s.Latched)
        {
            s.StuckSince = -1f;
            return;
        }
        if (s.StuckSince < 0f) s.StuckSince = now;
        if (now - s.StuckSince < WhyAfter || now < s.NextWhy) return;
        s.NextWhy = now + WhySeconds;
        var head = pc.Head.position;
        var out_ = hand.transform.position - head;
        string why = !Empty(hand, pc, s) ? "their game says that hand holds something"
            : !pc.IsAlive ? "they're dead"
            : !Playing(player) ? $"they're in the {player.StateManager?.CurrentStateType} state"
            : !Attuned(hand, pc, s) ? "nothing is attuned to that hand, or they don't have its Attuned skill"
            : !Rested(hand, pc, s) ? "that hand held their weapon a moment ago"
            : !Out(hand, head, s) && !s.Double ? $"the hand is {new Vector2(out_.x, out_.z).magnitude:F2} m out from the head (a call needs {Needed(s):F2}) "
                + $"and {-out_.y:F2} m below it (at most {Config.RecallMaxDrop:F2})"
            : $"it's held out but hasn't called (grip held {now - s.Since:F1} s, out {(s.OutSince < 0f ? 0f : now - s.OutSince):F1} s, "
                + $"weapon {(Hammers.Of(id, HandOf(pc, hand)) != null ? "loaded" : "parked")})";
        Core.Log.Msg($"{player.UserInfo.Username} grips an empty {(hand == pc.LeftController ? "left" : "right")} hand but can't call: {why}.");
    }

    // Gripping with nothing in it as far as the server knows (the client may say otherwise).
    private static bool Squeezed(Controller c) =>
        c != null && c.Interactor != null && !c.Interactor.IsInteracting && Grip(c) >= Config.RecallGrip;

    // A command or test can call the hammer as if the hand were held out.
    // How long after the trigger is let go a call still opens Stormbreaker's Bifrost.
    public const float TriggerGrace = 1f;

    // A command's call is held as if gripped (for a while).
    public static bool Forced(Player player) =>
        player?.UserInfo != null && States.TryGetValue(player.UserInfo.Identifier, out var s) && Time.time < s.ForcedUntil;

    public static bool Trigger(Player player, Controller hand, float holdSeconds = 30f)
    {
        int id = player.UserInfo.Identifier;
        if (!States.TryGetValue(id, out var s)) States[id] = s = new State { Id = id };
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
        var h = HandOf(player.PlayerController, hand);
        var b = Hammers.Of(id, h);
        if (b == null)
        {
            var print = Store.Of(id, h);
            if (print == null) return false;
            // A sword or bow: fetched, not flown as a bound weapon.
            if (print.IsWhole)
            {
                if (!Skills.CanUse(player, Metals.DefOf(print, null))) return false;
                if (print.Pickup != null) return Fetch.Start(print, player, hand);
            }
            Core.Log.Msg($"{player.UserInfo.Username} called their parked {Hands.Name(h)}-hand weapon: loading where it is.");
            s.Waiting = true;
            Store.LoadChunkOf(id, h);
            return true;
        }
        if (b.Mode == Mode.Returning && b.Caller == player) return true;
        // The trigger held while calling a hovering Stormbreaker opens the Bifrost instead (charged, open sky, in sight);
        // otherwise it's an ordinary call.
        if (b.Stormbreaker && b.TriggerCounts && Bifrost.Try(b, player)) return true;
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
        if ((Odin.IsOn(id) ? Odin.Current(id) : Hammers.Of(id, HandOf(pc, hand))) is not { } b) return true;
        var way = move.normalized;
        // Nearly straight up hovers; up and to the side is a dash that way.
        if (way.y > 0.92f) Flight.Hover(b, player);
        else Flight.Dash(b, player, way);
        return true;
    }

    // The calling hand let go before it arrived: whatever it called drops where it is.
    private static void Released(int id, Controller hand)
    {
        foreach (var b in Hammers.Snapshot())
            if (b.Mode == Mode.Returning && b.CallerHand == hand && b.Caller?.UserInfo != null && b.Caller.UserInfo.Identifier == id) Flight.CancelRecall(b);
    }

    // The slot a controller calls: the hand it is (a command's odd controller counts as the right).
    private static Hand HandOf(PlayerController pc, Controller c) => Hands.Of(pc, c) ?? Hand.Right;

    // Something is attuned to this hand that they have the skill for (a parked one is loaded first, then checked), or
    // an admin in Odin mode calls with any hand.
    private static bool Attuned(Controller c, PlayerController pc, State s)
    {
        if (Odin.IsOn(s.Id)) return true;
        var h = HandOf(pc, c);
        return Hammers.Of(s.Id, h) is { } b ? Skills.CanUse(pc.NetworkPlayer, b.Def)
            : Store.Of(s.Id, h) is { } print && (!print.IsWhole || Skills.CanUse(pc.NetworkPlayer, Metals.DefOf(print, null)));
    }

    // This hand hasn't held one of their weapons a moment ago (letting go of it isn't a call).
    private static bool Rested(Controller c, PlayerController pc, State s) => Time.time - s.LastHeldAt[(int)HandOf(pc, c)] >= AfterHoldSeconds;

    // An empty gripping hand, or null; one held out first, as that one may be calling.
    private static Controller Gripping(PlayerController pc, State s)
    {
        var head = pc.Head.position;
        Controller r = pc.RightController, l = pc.LeftController;
        bool rg = Grips(r, pc, s), lg = Grips(l, pc, s);
        if (rg && Out(r, head, s)) return r;
        if (lg && Out(l, head, s)) return l;
        return rg ? r : lg ? l : null;
    }

    private static bool Holding(Controller c, PlayerController pc, State s) => Ready(c, pc, s) && Grip(c) >= Config.RecallGrip * 0.8f;

    private static bool Grips(Controller c, PlayerController pc, State s) => Ready(c, pc, s) && Grip(c) >= Config.RecallGrip;

    private static bool Ready(Controller c, PlayerController pc, State s) => Empty(c, pc, s) && Attuned(c, pc, s) && Rested(c, pc, s);

    // Holding nothing the server knows of, and nothing the client says it holds.
    private static bool Empty(Controller c, PlayerController pc, State s) =>
        c != null && c.Interactor != null && !c.Interactor.IsInteracting
        && (s.Busy & (c == pc.LeftController ? 1u : c == pc.RightController ? 2u : 0u)) == 0;

    // Held out from the body, nearly as far as this player reaches (RecallReachShare of it, at most RecallReach), and
    // not dropped below the head by more than RecallMaxDrop.
    private static bool Out(Controller c, Vector3 head, State s)
    {
        var hand = c.transform.position;
        var out_ = hand - head;
        return new Vector2(out_.x, out_.z).magnitude >= Needed(s) && head.y - hand.y <= Config.RecallMaxDrop;
    }

    // How far out this player's hand must be to call. Until they've reached out once, RecallReach.
    private static float Needed(State s) =>
        s.Reach < LeastReach ? Config.RecallReach : Mathf.Min(Config.RecallReach, s.Reach * Config.RecallReachShare);

    private static void Learn(State s, Controller c, Vector3 head)
    {
        if (c == null) return;
        var out_ = c.transform.position - head;
        if (head.y - c.transform.position.y > Config.RecallMaxDrop) return;
        float sideways = new Vector2(out_.x, out_.z).magnitude;
        if (sideways > s.Reach && sideways <= MostReach) s.Reach = sideways;
    }

    // For the grip command: the reach learnt and what a call needs now.
    public static string ReachOf(int id) =>
        States.TryGetValue(id, out var s) ? $"reach learnt {s.Reach:F2} m, a call needs {Needed(s):F2} m out" : "no reach learnt yet";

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
