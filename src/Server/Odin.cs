using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Runeforged;

// Admins get a tablet app listing every bound hammer, and Odin mode: hold, throw and call any hammer (a call goes to
// the one the arm points at). A hammer an Odin admin holds sparks instead of going to its owner.
internal static class Odin
{
    private sealed class State
    {
        public bool Admin;
        public float NextCheck;
        public bool On;
        // The hammer last called, caught or thrown in Odin mode: flicks act on it.
        public Bound Current;
        // A parked hammer to call once its chunk has loaded.
        public int SummonWhenLoaded;
        public Hand SummonHand;
        public float SummonUntil;
    }

    private const float CheckSeconds = 10f;
    private const float SparkSeconds = 1.2f;
    private static readonly Dictionary<int, State> States = new();
    private static readonly Dictionary<uint, float> Sparking = new();
    private static readonly List<uint> SparkScratch = new();
    private static float _nextSpark;

    public static int Count => States.Count;

    public static void Start() => Wire.FromClient += Received;

    public static bool IsOn(int id) => States.TryGetValue(id, out var s) && s.On;

    public static bool IsOn(Player p) => p?.UserInfo != null && IsOn(p.UserInfo.Identifier);

    // May act as this hammer's owner: its owner, or an admin in Odin mode.
    public static bool Wields(Bound b, Player p) => p?.UserInfo != null && (p.UserInfo.Identifier == b.Owner || IsOn(p.UserInfo.Identifier));

    // An admin in Odin mode holding it, if one is.
    public static Player AdminHolding(Bound b)
    {
        foreach (var interactor in b.Pickup.Interactors)
        {
            var who = interactor?.Controller?.PlayerController?.NetworkPlayer;
            if (IsOn(who)) return who;
        }
        return null;
    }

    public static void Left(Player player)
    {
        if (player?.UserInfo != null) States.Remove(player.UserInfo.Identifier);
    }

    // A hammer that was unbound: nobody wields it in Odin mode any more.
    public static void Forget(Bound b)
    {
        foreach (var s in States.Values)
            if (s.Current == b) s.Current = null;
        if (b.Entity != null) Sparking.Remove(b.Entity.Identifier);
    }

    public static void Used(Player player, Bound b)
    {
        if (player?.UserInfo != null && States.TryGetValue(player.UserInfo.Identifier, out var s) && s.On) s.Current = b;
    }

    public static Bound Current(int id) =>
        States.TryGetValue(id, out var s) && s.Current != null && s.Current.Entity != null
        && Hammers.OfEntity(s.Current.Entity.Identifier) == s.Current ? s.Current : null;

    // The bound hammer the arm (head to hand) points at most nearly, within OdinConeDegrees; null if none.
    public static Bound Aimed(PlayerController pc, Controller hand)
    {
        var head = pc.Head.position;
        var way = Flight.Hand(hand) - head;
        if (way.sqrMagnitude < 0.0001f) return null;
        way.Normalize();
        Bound best = null;
        float bestAngle = Config.OdinConeDegrees;
        int id = pc.NetworkPlayer?.UserInfo?.Identifier ?? 0;
        foreach (var b in Hammers.All)
        {
            if (b.Trial || b.Body == null || Weight.HeldBy(b, id)) continue;
            float angle = Vector3.Angle(way, b.Body.worldCenterOfMass - head);
            if (angle < bestAngle)
            {
                best = b;
                bestAngle = angle;
            }
        }
        return best;
    }

    // Sparks on a hammer for a moment (its owner calling it from an admin's hand).
    public static void Spark(Bound b)
    {
        if (b.Entity == null) return;
        if (!Sparking.ContainsKey(b.Entity.Identifier)) Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        Sparking[b.Entity.Identifier] = Time.time + SparkSeconds;
    }

    private static float _nextTick;

    public static void Tick()
    {
        float now = Time.time;
        if (now < _nextTick) return;
        _nextTick = now + 0.2f;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            if (!States.TryGetValue(id, out var s)) States[id] = s = new State();
            if (now >= s.NextCheck)
            {
                s.NextCheck = now + CheckSeconds;
                bool admin = Access.IsAdmin(player);
                // Said again each time to admins, so a client that has just loaded in catches up.
                if (admin || s.Admin) Wire.Send(player, WireKind.Admin, 0, admin);
                if (admin) Wire.Send(player, WireKind.Odin, 0, s.On);
                if (admin != s.Admin)
                {
                    s.Admin = admin;
                    if (!admin && s.On) Set(player, s, false);
                }
            }
            if (s.SummonWhenLoaded != 0)
            {
                if (now > s.SummonUntil) s.SummonWhenLoaded = 0;
                else if (Hammers.Of(s.SummonWhenLoaded, s.SummonHand) is { } b)
                {
                    s.SummonWhenLoaded = 0;
                    Summon(player, s, b);
                }
            }
        }
        if (Sparking.Count == 0 || now < _nextSpark) return;
        _nextSpark = now + 0.3f;
        SparkScratch.Clear();
        foreach (var pair in Sparking)
        {
            if (now > pair.Value) SparkScratch.Add(pair.Key);
            else Wire.SendToAll(WireKind.Shock, pair.Key, true);
        }
        foreach (var id in SparkScratch) Sparking.Remove(id);
    }

    private static void Received(Player player, WireMessage m)
    {
        var kind = (WireKind)m.Kind;
        if (kind is not (WireKind.Odin or WireKind.List or WireKind.Act) || player.UserInfo == null) return;
        if (!States.TryGetValue(player.UserInfo.Identifier, out var s) || !s.Admin)
        {
            Core.Log.Msg($"{player.UserInfo.Username} asked for Runeforged's admin {kind} without an admin role.");
            Note(player, "Only admins can do that here.");
            return;
        }
        switch (kind)
        {
            case WireKind.Odin: Set(player, s, m.On); break;
            case WireKind.List: List(player); break;
            case WireKind.Act: Act(player, s, (int)m.Entity, m.Text); break;
        }
    }

    // The console's way in, for tests.
    public static string Force(Player player, bool on)
    {
        if (player?.UserInfo == null) return "No such player.";
        if (!States.TryGetValue(player.UserInfo.Identifier, out var s)) States[player.UserInfo.Identifier] = s = new State();
        Set(player, s, on);
        return $"Odin mode {(on ? "on" : "off")} for {player.UserInfo.Username}.";
    }

    private static void Set(Player player, State s, bool on)
    {
        s.On = on;
        if (!on) s.Current = null;
        Wire.Send(player, WireKind.Odin, 0, on);
        Note(player, on ? "Odin mode on: you can hold, throw and call any hammer. Point to call one."
            : "Odin mode off: your own hammer answers you again.");
        Core.Log.Msg($"{player.UserInfo.Username} turned Odin mode {(on ? "on" : "off")}.");
    }

    private static void Note(Player player, string text) => Wire.Send(player, WireKind.Note, 0, false, text);

    // Row: owner id, owner name, state, metres from you, x y z, held by, notes.
    private static void List(Player player)
    {
        var head = player.PlayerController?.Head?.position ?? Vector3.zero;
        var rows = new List<string>();
        foreach (var b in Hammers.All)
        {
            if (b.Trial || b.Body == null) continue;
            var pos = b.Body.position;
            string state = b.Mode switch
            {
                Mode.Idle => b.Pickup.IsInteractedWith ? "held" : b.Pickup.IsDocked ? "stowed" : "lying",
                Mode.Thrown or Mode.Homing => "thrown",
                Mode.Returning => "called by " + (b.Caller?.UserInfo?.Username ?? "?"),
                Mode.Hover => "hovering",
                _ => b.Mode.ToString(),
            };
            string notes = (b.Empowered ? "empowered " : "") + (b.Overcharged ? "overcharged " : "") + (b.Pinned ? "pinned" : "");
            rows.Add(Row(b.Owner, b.Hand, b.OwnerName, state, Vector3.Distance(head, pos), pos, Weight.Holder(b)?.UserInfo?.Username ?? "", notes.Trim()));
        }
        foreach (var p in Store.AllPrints)
            if (Hammers.Of(p.Owner, p.Hand) == null)
                rows.Add(Row(p.Owner, p.Hand, p.OwnerName, "parked", Vector3.Distance(head, p.Position), p.Position, "", p.Chunk));
        Wire.Send(player, WireKind.List, (uint)rows.Count, false);
        foreach (var r in rows) Wire.Send(player, WireKind.Row, 0, false, r);
    }

    private static string Row(int owner, Hand hand, string name, string state, float distance, Vector3 at, string holder, string notes) =>
        string.Join("\t", owner.ToString(CultureInfo.InvariantCulture), Clean(name) + $" ({Hands.Name(hand)})", state,
            distance.ToString("F0", CultureInfo.InvariantCulture),
            string.Format(CultureInfo.InvariantCulture, "{0:F0} {1:F0} {2:F0}", at.x, at.y, at.z), Clean(holder), Clean(notes), Hands.Name(hand));

    private static string Clean(string s) => (s ?? "").Replace('\t', ' ');

    // The tablet says which hand's weapon as "action@hand".
    private static void Act(Player admin, State s, int owner, string text)
    {
        int at = text.IndexOf('@');
        string action = at < 0 ? text : text.Substring(0, at);
        string done = Do(admin, s, owner, at < 0 ? null : Hands.Parse(text.Substring(at + 1)), action);
        Note(admin, done);
        if (action != "debug" && !action.StartsWith("ragnarok", System.StringComparison.Ordinal)) List(admin);
    }

    // A tablet action (summon, goto, hover, drop, unbind) on owner's hammer for this player, from the console.
    // No hand given: the right hand's weapon if it has one, else the left's.
    public static string Do(Player player, int owner, Hand? hand, string action)
    {
        int id = player.UserInfo.Identifier;
        if (!States.TryGetValue(id, out var s)) States[id] = s = new State();
        return Do(player, s, owner, hand, action);
    }

    private static string Do(Player admin, State s, int owner, Hand? which, string action)
    {
        var hand = which ?? (Store.Has(owner, Hand.Right) ? Hand.Right : Hand.Left);
        var b = Hammers.Of(owner, hand);
        var print = Store.Of(owner, hand);
        string who = b?.OwnerName ?? print?.OwnerName ?? owner.ToString(CultureInfo.InvariantCulture);
        string done;
        switch (action)
        {
            case "summon":
                if (b != null) done = Summon(admin, s, b);
                else if (print != null)
                {
                    s.SummonWhenLoaded = owner;
                    s.SummonHand = hand;
                    s.SummonUntil = Time.time + 10f;
                    Store.LoadChunkOf(owner, hand);
                    done = $"Loading {who}'s hammer's chunk; it comes when it's in.";
                }
                else done = $"{who} has no bound hammer.";
                break;
            case "goto":
                var to = b?.Body != null ? b.Body.position : print?.Position;
                if (to == null || admin.PlayerController == null) done = $"{who} has no bound hammer.";
                else
                {
                    admin.PlayerController.ForceTeleportTo(to.Value + Vector3.up * 0.5f);
                    done = $"Sent you to {who}'s hammer.";
                }
                break;
            case "hover":
                if (b == null) done = $"{who}'s hammer isn't loaded.";
                else
                {
                    Flight.Hover(b, admin);
                    done = b.Mode == Mode.Hover ? $"{who}'s hammer hovers." : $"Someone holds {who}'s hammer.";
                }
                break;
            case "drop":
                if (b == null) done = $"{who}'s hammer isn't loaded.";
                else
                {
                    Flight.Stop(b);
                    if (b.Pickup.IsInteractedWith) b.Pickup.ForceDrop(isForcingClient: true);
                    if (b.Pickup.IsDocked) b.Pickup.Undock(null, isScalingBack: true, 1);
                    done = $"{who}'s hammer dropped where it is.";
                }
                break;
            case "unbind":
                if (b != null) Hammers.Unbind(b, $"{admin.UserInfo.Username} unbound it", forget: true);
                else Store.Forget(owner, hand);
                done = b != null || print != null ? $"Unbound {who}'s hammer." : $"{who} has no bound hammer.";
                break;
            case "ragnarok start":
                done = Ragnarok.Start(admin);
                break;
            case "ragnarok stop":
                done = Ragnarok.Stop(admin.UserInfo.Username);
                break;
            case "ragnarok clear":
                done = Ragnarok.Clear();
                break;
            case "ragnarok status":
                done = Ragnarok.Status();
                break;
            case "debug":
                Config.Debug = !Config.Debug;
                done = $"Server debug logs {(Config.Debug ? "on" : "off")}.";
                break;
            default:
                done = $"Unknown action {action}.";
                break;
        }
        Core.Log.Msg($"{admin.UserInfo.Username} (admin): {action} {who}: {done}");
        return done;
    }

    // Calls it to the admin's empty hand, right first.
    private static string Summon(Player admin, State s, Bound b)
    {
        var pc = admin.PlayerController;
        if (pc == null) return "You have no body.";
        var hand = Free(pc.RightController) ? pc.RightController : Free(pc.LeftController) ? pc.LeftController : null;
        if (hand == null) return "Empty a hand first.";
        if (!Flight.Recall(b, admin, hand)) return $"{b.OwnerName}'s hammer won't come (you or another admin hold it).";
        if (s.On) s.Current = b;
        return $"{b.OwnerName}'s hammer is on its way.";
    }

    private static bool Free(Controller c) => c != null && c.Interactor != null && !c.Interactor.IsInteracting;
}
