using System.Collections.Generic;
using System.Globalization;
using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// Hofund, Heimdall's sword (HofundSword). A player with the Melee Attuned skill who holds it straight up over their head
// for a moment opens the Bifrost: the Heimdall mod's, which takes everyone and everything near them up to its bridge.
// Up there, their game lets them point the sword at a destination (Destinations) and pull the trigger: everyone on the
// bridge goes down there, spread round its landing spot; pointed straight up, everyone goes back where they came from.
// While such a holder is on the bridge, Heimdall is told it has a keeper; with none (and no admin), Heimdall sends
// everyone back, so nobody is left stranded by someone logging off.
// Without Heimdall, raising it opens a mini Bifrost: a circle on the ground round the holder (Stormbreaker's size).
// Sending takes everyone standing in it; pointing straight up brings them back round where the circle was. It closes
// after MiniSeconds, once they're back, or when the holder lets go of Hofund.
internal static class Hofund
{
    // How long it's held up; how far the hand is over the head; how upright the blade (dot with up); the least time
    // between raises.
    private const float RaiseSeconds = 1.5f, AboveHead = 0.1f, Upright = 0.8f, AgainSeconds = 5f, CheckSeconds = 0.1f;
    // How often Heimdall is asked where the bridge is (only while someone holds Hofund), told it has a keeper, and
    // the least time between one holder's sends.
    private const float StatusSeconds = 1f, KeepSeconds = 2f, SendAgainSeconds = 3f, RallySpread = 3f, MiniSeconds = 60f;
    private static readonly Dictionary<int, State> States = new();
    private static float _nextCheck, _nextStatus, _nextKeep;
    private static bool _missingSaid;

    // The bridge as Heimdall last said (written from a worker thread, read here: plain values only).
    private static volatile string _bridge = "closed";

    private sealed class State
    {
        // What each hand last held (top level), and its gold great blade if it's Hofund.
        public Pickup Right, Left;
        public CraftingPart RightBlade, LeftBlade;
        public float RaisedSince = -1f, LastAt = -100f, SentAt = -100f, NextSight;
        public int Seen;
        public bool Steering; // their game was told they can send (from the bridge or their mini Bifrost)
    }

    // An open mini Bifrost: where its circle is, and who it sent.
    private sealed class Mini
    {
        public Vector3 Origin;
        public float OpenedAt;
        public uint Circle;
        public List<PlayerController> Went;
    }

    private static readonly Dictionary<int, Mini> Minis = new();

    public static void Start() => Wire.FromClient += (player, m) =>
    {
        if ((WireKind)m.Kind == WireKind.Hofund && player?.UserInfo != null) Send(player, m.Text);
    };

    public static void Left(Player player)
    {
        if (player?.UserInfo == null) return;
        States.Remove(player.UserInfo.Identifier);
        Close(player.UserInfo.Identifier, "its holder left");
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _nextCheck) return;
        _nextCheck = now + CheckSeconds;
        bool anyHolder = false, keep = now >= _nextKeep;
        if (keep) _nextKeep = now + KeepSeconds;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            var pc = player.PlayerController;
            int id = player.UserInfo.Identifier;
            CraftingPart blade = null;
            var hand = pc == null || !pc.IsAlive || !Recall.Playing(player) ? null : HandOn(pc, out blade, id);
            States.TryGetValue(id, out var s);
            bool onBridge = hand != null && OnBridge(pc.PlayerFeetPosition);
            Minis.TryGetValue(id, out var mini);
            if (mini != null && (hand == null || now - mini.OpenedAt > MiniSeconds))
            {
                Close(id, hand == null ? "Hofund was let go of" : "time ran out");
                mini = null;
            }
            bool steering = (onBridge || mini != null) && Skills.CanUse(player, Weapons.Hofund);
            if (s != null && s.Steering != steering)
            {
                s.Steering = steering;
                Wire.Send(player, WireKind.Hofund, 0, steering);
            }
            if (hand == null)
            {
                if (s != null) s.RaisedSince = -1f;
                continue;
            }
            anyHolder = true;
            Ranks.Sight(player, hand == pc.RightController ? s.Right : s.Left, ref s.NextSight, ref s.Seen);
            if (steering && onBridge && keep) HeimdallMod.Run($"heimdall bifrost-keep {HeimdallMod.Quote(player.UserInfo.Username)}", Missing);
            // Up on the bridge, or with a mini Bifrost open, raising it does nothing (it's already open): the trigger
            // does the rest.
            if (onBridge || mini != null || !Raised(pc, hand, blade))
            {
                s.RaisedSince = -1f;
                continue;
            }
            if (s.RaisedSince < 0f) s.RaisedSince = now;
            if (now - s.RaisedSince < RaiseSeconds || now - s.LastAt < AgainSeconds) continue;
            s.RaisedSince = -1f;
            RuneMarks.Flare(HofundSword.Held(hand), Futhark.Dagaz);
            Raise(player, s);
        }
        if (anyHolder && now >= _nextStatus && HeimdallMod.Present)
        {
            _nextStatus = now + StatusSeconds;
            HeimdallMod.Ask("heimdall bifrost-status", answer => _bridge = answer, Missing);
        }
    }

    // Pulled the trigger on the bridge: everyone on it goes to that destination, or back ("back").
    private static void Send(Player player, string what)
    {
        string name = player.UserInfo.Username;
        var pc = player.PlayerController;
        int id = player.UserInfo.Identifier;
        CraftingPart blade = null;
        var hand = pc == null ? null : HandOn(pc, out blade, id);
        if (hand == null || !States.TryGetValue(id, out var s)) return;
        Minis.TryGetValue(id, out var mini);
        bool onBridge = OnBridge(pc.PlayerFeetPosition);
        if (!Skills.CanUse(player, Weapons.Hofund) || (!onBridge && mini == null) || Time.time - s.SentAt < SendAgainSeconds) return;
        if (!onBridge)
        {
            if (SendMini(player, hand, blade, mini, what)) s.SentAt = Time.time;
            return;
        }
        string command;
        if (what == "back")
        {
            command = "heimdall bifrost-back";
            Core.Log.Msg($"{name} pointed Hofund up: everyone on the Bifrost goes back.");
        }
        else if (what == "player")
        {
            // Rally (rank III): the player the blade points at, anywhere in sight.
            var top = HofundSword.Held(hand);
            if (Store.Of(top) is not { Rank: >= 3 }
                || Ranks.Rallied(player, HofundSword.Middle(blade), HofundSword.Pointing(top, blade)) is not { PlayerController: { } to } rallied) return;
            var feet = to.PlayerFeetPosition;
            var inv = CultureInfo.InvariantCulture;
            command = $"heimdall bifrost-send {feet.x.ToString("F1", inv)} {feet.y.ToString("F1", inv)} {feet.z.ToString("F1", inv)} {RallySpread.ToString("F1", inv)}";
            Core.Log.Msg($"{name} pointed Hofund at {rallied.UserInfo?.Username}: everyone on the Bifrost goes to them.");
        }
        else if (Destinations.Find(what) is { } d)
        {
            var inv = CultureInfo.InvariantCulture;
            command = $"heimdall bifrost-send {d.Landing.x.ToString("F1", inv)} {d.Landing.y.ToString("F1", inv)} {d.Landing.z.ToString("F1", inv)} {d.Spread.ToString("F1", inv)}";
            Core.Log.Msg($"{name} pointed Hofund at {d.Name}: everyone on the Bifrost goes there.");
        }
        else return;
        s.SentAt = Time.time;
        HeimdallMod.Run(command, Missing);
    }

    // From a mini Bifrost: everyone in its circle to a destination (or to a player, Rally), or everyone it sent back.
    private static bool SendMini(Player player, Controller hand, CraftingPart blade, Mini mini, string what)
    {
        string name = player.UserInfo.Username;
        float radius = Config.BifrostRadius;
        if (what == "back")
        {
            if (mini.Went == null) return false;
            Bifrost.Bring(mini.Went, mini.Origin, radius);
            Core.Log.Msg($"{name} pointed Hofund up: the {mini.Went.Count} the mini Bifrost sent come back.");
            Close(player.UserInfo.Identifier, null);
            return true;
        }
        // Once only: the circle's company has gone; the way left is back.
        if (mini.Went != null) return false;
        Vector3 to;
        float spread;
        string where;
        if (what == "player")
        {
            var top = HofundSword.Held(hand);
            if (Store.Of(top) is not { Rank: >= 3 }
                || Ranks.Rallied(player, HofundSword.Middle(blade), HofundSword.Pointing(top, blade)) is not { PlayerController: { } at } rallied) return false;
            (to, spread, where) = (at.PlayerFeetPosition, RallySpread, rallied.UserInfo?.Username);
        }
        else if (Destinations.Find(what) is { } d) (to, spread, where) = (d.Landing, d.Spread, d.Name);
        else return false;
        mini.Went = Bifrost.Take(mini.Origin, radius, to, spread);
        Core.Log.Msg($"{name} pointed Hofund at {where}: the mini Bifrost sends {mini.Went.Count} there.");
        return true;
    }

    private static void Close(int id, string why)
    {
        if (!Minis.TryGetValue(id, out var mini)) return;
        Minis.Remove(id);
        Runeworks.Fx.Stop(mini.Circle);
        if (why != null && Config.Debug) Core.Log.Msg($"A mini Bifrost closes: {why}.");
    }

    // On the bridge Heimdall last described ("open x y z halfWidth halfLength"), or just off its edges.
    private static bool OnBridge(Vector3 feet)
    {
        var parts = _bridge.Split(' ');
        if (parts.Length < 6 || parts[0] != "open") return false;
        var inv = CultureInfo.InvariantCulture;
        if (!float.TryParse(parts[1], NumberStyles.Float, inv, out float x) || !float.TryParse(parts[2], NumberStyles.Float, inv, out float y)
            || !float.TryParse(parts[3], NumberStyles.Float, inv, out float z) || !float.TryParse(parts[4], NumberStyles.Float, inv, out float halfWidth)
            || !float.TryParse(parts[5], NumberStyles.Float, inv, out float halfLength)) return false;
        return Mathf.Abs(feet.y - y) <= 15f && Mathf.Abs(feet.x - x) <= halfWidth + 3f && Mathf.Abs(feet.z - z) <= halfLength + 3f;
    }

    // Heimdall's Bifrost commands failing: an older Heimdall, or none. Said once.
    private static void Missing(string why)
    {
        if (_missingSaid) return;
        _missingSaid = true;
        Core.Log.Msg($"Hofund: Heimdall's Bifrost commands didn't work ({why}). Sending people from the bridge needs a Heimdall with bifrost-status, -send, -back and -keep.");
    }

    // The hand holding Hofund, and its blade; null if neither does.
    private static Controller HandOn(PlayerController pc, out CraftingPart blade, int id)
    {
        if (!States.TryGetValue(id, out var s))
        {
            s = new State();
            States[id] = s;
        }
        blade = BladeIn(pc.RightController, Hand.Right, id, ref s.Right, ref s.RightBlade);
        if (blade != null) return pc.RightController;
        blade = BladeIn(pc.LeftController, Hand.Left, id, ref s.Left, ref s.LeftBlade);
        return blade != null ? pc.LeftController : null;
    }

    // Hofund's blade if this hand holds Hofund attuned to it (the blade looked for again only when what it holds
    // changes).
    private static CraftingPart BladeIn(Controller hand, Hand which, int id, ref Pickup held, ref CraftingPart blade)
    {
        var top = HofundSword.Held(hand);
        if (top != held)
        {
            held = top;
            blade = top == null ? null : HofundSword.AnyBladeOf(top);
        }
        return blade != null && Store.Of(top) is { } p && p.Legend == Weapons.Hofund.Id && p.Owner == id && p.Hand == which ? blade : null;
    }

    // Straight up over the head: the hand above it, the blade pointing up from the hand.
    private static bool Raised(PlayerController pc, Controller hand, CraftingPart blade)
    {
        if (hand.transform.position.y < pc.Head.position.y + AboveHead) return false;
        return Vector3.Dot(HofundSword.Pointing(HofundSword.Held(hand), blade), Vector3.up) >= Upright;
    }

    // How Hofund is held now, for the console.
    public static string Pose(Player player)
    {
        var pc = player.PlayerController;
        CraftingPart blade = null;
        var hand = pc == null ? null : HandOn(pc, out blade, player.UserInfo.Identifier);
        if (hand == null) return $"{player.UserInfo.Username} isn't holding Hofund.";
        var at = hand.transform.position;
        var dir = HofundSword.Pointing(HofundSword.Held(hand), blade);
        var aimed = Destinations.Up(dir) ? "straight up (back)" : Destinations.Aimed(HofundSword.Middle(blade), dir)?.Name ?? "nothing";
        return $"Hand {at.y - pc.Head.position.y:F2} m over the head (needs {AboveHead}), blade {Vector3.Dot(dir, Vector3.up):F2} upright"
            + $" (needs {Upright}), {(Raised(pc, hand, blade) ? "raised" : "not raised")}; {(OnBridge(pc.PlayerFeetPosition) ? "on" : "not on")} the Bifrost,"
            + $" pointing at {aimed}.";
    }

    // Raised long enough (or from the console): open the Bifrost on them.
    public static string Raise(Player player, bool mini = false)
    {
        var pc = player.PlayerController;
        int id = player.UserInfo.Identifier;
        if (pc == null || HandOn(pc, out _, id) == null) return $"{player.UserInfo.Username} isn't holding Hofund.";
        return Raise(player, States[id], mini);
    }

    // As pulling the trigger aiming at a destination (or "back") would, from the console.
    public static string SendFrom(Player player, string what)
    {
        if (what != "back" && what != "player" && Destinations.Find(what) == null)
            return $"Destinations: back, player, {string.Join(", ", System.Linq.Enumerable.Select(Destinations.All, d => d.Id))}.";
        var pc = player.PlayerController;
        if (pc == null || HandOn(pc, out _, player.UserInfo.Identifier) == null) return $"{player.UserInfo.Username} isn't holding Hofund.";
        if (!OnBridge(pc.PlayerFeetPosition) && !Minis.ContainsKey(player.UserInfo.Identifier))
            return $"{player.UserInfo.Username} isn't on the Bifrost (as Heimdall last said: {_bridge}) and has no mini Bifrost open.";
        Send(player, what);
        return $"Sent: {what}.";
    }

    private static string Raise(Player player, State s, bool mini = false)
    {
        string name = player.UserInfo.Username;
        if (!Skills.CanUse(player, Weapons.Hofund))
        {
            Core.Log.Msg($"{name} raised Hofund, but doesn't have the Melee Attuned skill.");
            return $"{name} doesn't have the Melee Attuned skill.";
        }
        s.LastAt = Time.time;
        if (mini || !HeimdallMod.Present) return OpenMini(player);
        HeimdallMod.Run($"heimdall bifrost {HeimdallMod.Quote(name)}", why =>
            Core.Log.Msg($"Hofund: the Bifrost didn't open for {name} ({why}). It needs the Heimdall mod on the server."));
        Core.Log.Msg($"{name} raised Hofund: the Bifrost opens.");
        return $"{name} raised Hofund: the Bifrost opens.";
    }

    // Without Heimdall: the circle round the holder, open for MiniSeconds.
    private static string OpenMini(Player player)
    {
        var feet = player.PlayerController.PlayerFeetPosition;
        float radius = Config.BifrostRadius;
        int id = player.UserInfo.Identifier;
        Close(id, null);
        Minis[id] = new Mini
        {
            Origin = feet, OpenedAt = Time.time,
            Circle = Runeworks.Fx.Play("bifrost-scorch", feet, new Runeworks.FxOptions { Duration = MiniSeconds, Scale = radius / 2f }),
        };
        Runeworks.Fx.Play("bifrost", feet, new Runeworks.FxOptions { Duration = 1.5f, Scale = radius / 2f });
        string said = $"{player.UserInfo.Username} raised Hofund: a mini Bifrost opens round them.";
        Core.Log.Msg(said);
        return said;
    }
}
