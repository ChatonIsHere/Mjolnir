using System.Collections.Generic;
using TabletUILib;

namespace Runeforged;

// The Mjolnir app, in the Dox Box bubble with the Mjolnir badge (TabletUILib, optional: this class only loads when
// it's there). Everyone gets their own settings; admins also get the admin pages, which only show what the server sends
// and ask it to act.
internal static class Tablet
{
    private sealed class Row
    {
        public uint Owner;
        // Which of the owner's hands it's attuned to ("left" or "right").
        public string Hand;
        public string Name, State, Distance, At, Holder, Notes;
        public bool Parked => State == "parked";
    }

    private static bool _added, _admin, _odin, _asking;
    private static string _note = "", _event = "";
    private static int _expected;
    private static readonly List<Row> Rows = new();

    // At startup: the wheel is built once per hand menu, from what's there by then.
    public static void Register()
    {
        if (_added) return;
        _added = true;
        DoxBox.Bubble().App("Runeforged", "RUNE", Home).Image("Runeforged.Tablet.png", "Runeforged");
    }

    public static void Admin(bool on)
    {
        _admin = on;
        if (!on) _odin = false;
        Refresh();
    }

    public static void Odin(bool on)
    {
        _odin = on;
        Refresh();
    }

    // News for everyone (Ragnarok), at the top of the app.
    public static void Event(string text)
    {
        _event = text ?? "";
        Refresh();
    }

    public static void Note(string text)
    {
        _note = text ?? "";
        Refresh();
    }

    public static void List(int count)
    {
        Rows.Clear();
        _expected = count;
        _asking = count > 0;
        Refresh();
    }

    public static void Add(string text)
    {
        var f = (text ?? "").Split('\t');
        if (f.Length < 7 || !uint.TryParse(f[0], out uint owner)) return;
        Rows.Add(new Row { Owner = owner, Name = f[1], State = f[2], Distance = f[3], At = f[4], Holder = f[5], Notes = f[6], Hand = f.Length > 7 ? f[7] : "" });
        if (Rows.Count >= _expected) _asking = false;
        Refresh();
    }

    // A new server: nothing from the last one carries over.
    public static void Clear()
    {
        _admin = _odin = _asking = false;
        _note = _event = "";
        Rows.Clear();
    }

    private static void Refresh()
    {
        if (_added && TabletUI.IsOpen) TabletUI.Refresh();
    }

    private static Player Me => PlayerController.Current != null ? PlayerController.Current.NetworkPlayer : null;

    private static void Ask()
    {
        _asking = true;
        Wire.SendToServer(Me, WireKind.List, 0, false);
    }

    private static void Act(uint owner, string action) => Wire.SendToServer(Me, WireKind.Act, owner, false, action);

    // An action on one weapon: the server reads "action@hand".
    private static void Act(Row r, string action) => Act(r.Owner, string.IsNullOrEmpty(r.Hand) ? action : action + "@" + r.Hand);

    private static Page Home()
    {
        var page = new Page("RUNEFORGED", string.IsNullOrEmpty(_event) ? "Your settings" : _event)
            .Toggle("Call with a double grip", () => Settings.DoubleGrip, v => Settings.DoubleGrip = v)
            .Text("Grip once and let go, then grip and hold: your hammer comes from anywhere")
            .Toggle("Rumble as it comes", () => Settings.CallRumble, v => Settings.CallRumble = v)
            .Toggle("Rumble as it spins", () => Settings.SpinRumble, v => Settings.SpinRumble = v)
            .Toggle("Heimdall's sight", () => Settings.Sight, v => Settings.Sight = v)
            .Toggle("Lodestone pulls ore to you", () => Settings.Lodestone, v => Settings.Lodestone = v);
        return _admin ? page.Button("Admin", "Odin mode, every bound hammer, server logs", () => TabletUI.Go(AdminHome)) : page;
    }

    private static Page AdminHome()
    {
        if (!_admin) return new Page("MJOLNIR ADMIN", "Only for admins on this server.");
        return new Page("MJOLNIR ADMIN", string.IsNullOrEmpty(_note) ? "Admin" : _note)
            .Toggle("Odin mode", () => _odin, v => Wire.SendToServer(Me, WireKind.Odin, 0, v))
            .Text(_odin ? "Hold, throw and empower any hammer; call one by pointing at it" : "Your own hammer answers you")
            .Button("Bound hammers", Rows.Count > 0 ? $"{Rows.Count} last seen" : "see them all", () =>
            {
                Ask();
                TabletUI.Go(HammerList);
            })
            .Button("Ragnarok", "a storm and waves of creatures round you", () =>
            {
                Act(0, "ragnarok status");
                TabletUI.Go(RagnarokPage);
            })
            .Button("Server debug logs", "turn on or off", () => Act(0, "debug"));
    }

    private static Page RagnarokPage()
    {
        if (!_admin) return new Page("RAGNAROK", "Only for admins on this server.");
        return new Page("RAGNAROK", string.IsNullOrEmpty(_note) ? "The end of the world, on demand" : _note)
            .Text("A storm sets in, legendary hammers glow and charge faster, and five waves of creatures come down on lightning round where you stand")
            .Button("Start", "centred on you", () => Act(0, "ragnarok start"))
            .Button("Stop", "the storm passes; its creatures stay", () => Act(0, "ragnarok stop"))
            .Button("Clear up", "remove every creature it brought", () => Act(0, "ragnarok clear"))
            .Button("Status", "ask the server", () => Act(0, "ragnarok status"));
    }

    private static Page HammerList()
    {
        var page = new Page("BOUND HAMMERS", _asking ? "asking the server..." : Rows.Count == 0 ? "none bound" : _note);
        foreach (var r in Rows)
        {
            var row = r;
            page.Link(row.Name, $"{row.State}, {row.Distance} m", () => Detail(row.Owner, row.Hand));
        }
        return page.Button("Refresh", "ask again", Ask);
    }

    private static Row Find(uint owner, string hand)
    {
        foreach (var r in Rows)
            if (r.Owner == owner && r.Hand == hand) return r;
        return null;
    }

    private static Page Detail(uint owner, string hand)
    {
        var r = Find(owner, hand);
        if (r == null) return new Page("HAMMER", "Not bound any more.").Button("Refresh", Ask);
        var page = new Page(r.Name.ToUpperInvariant(), string.IsNullOrEmpty(_note) ? r.State : _note)
            .Text("State", r.State)
            .Text("Distance", r.Distance + " m")
            .Text("At", r.At);
        if (!string.IsNullOrEmpty(r.Holder)) page.Text("Held by", r.Holder);
        if (!string.IsNullOrEmpty(r.Notes)) page.Text(r.Parked ? "Chunk" : "Notes", r.Notes);
        page.Button("Summon it", r.Parked ? "loads it, then calls it to your hand" : "to your empty hand", () => Act(r, "summon"))
            .Button("Go to it", "teleports you there", () => Act(r, "goto"));
        if (!r.Parked)
            page.Button("Hover", "where it is", () => Act(r, "hover"))
                .Button("Drop", "out of any hand or bag, flight stopped", () => Act(r, "drop"));
        return page.Link("Unbind", "asks first", () => Unbind(owner, hand));
    }

    private static Page Unbind(uint owner, string hand)
    {
        var r = Find(owner, hand);
        return new Page("UNBIND?", r != null ? $"{r.Name} loses their hammer for good" : "")
            .Button("Unbind it", () =>
            {
                if (r != null) Act(r, "unbind");
                TabletUI.Back();
            })
            .Button("Keep it", TabletUI.Back);
    }
}
