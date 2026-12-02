using System.Collections.Generic;
using TabletUILib;

namespace Mjolnir;

// The Mjolnir app, in the Dox Box bubble with the Mjolnir badge (TabletUILib, optional: this class only loads when
// it's there). Everyone gets their own settings; admins also get the admin pages, which only show what the server sends
// and ask it to act.
internal static class MjolnirTablet
{
    private sealed class Row
    {
        public uint Owner;
        public string Name, State, Distance, At, Holder, Notes;
        public bool Parked => State == "parked";
    }

    private static bool _added, _admin, _odin, _asking;
    private static string _note = "";
    private static int _expected;
    private static readonly List<Row> Rows = new();

    // At startup: the wheel is built once per hand menu, from what's there by then.
    public static void Register()
    {
        if (_added) return;
        _added = true;
        DoxBox.Bubble().App("Mjolnir", "ODIN", Home).Image("Mjolnir.Tablet.png", "Mjolnir");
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
        Rows.Add(new Row { Owner = owner, Name = f[1], State = f[2], Distance = f[3], At = f[4], Holder = f[5], Notes = f[6] });
        if (Rows.Count >= _expected) _asking = false;
        Refresh();
    }

    // A new server: nothing from the last one carries over.
    public static void Clear()
    {
        _admin = _odin = _asking = false;
        _note = "";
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

    private static Page Home()
    {
        var page = new Page("MJOLNIR", "Your settings")
            .Toggle("Call with a double grip", () => Settings.DoubleGrip, v => Settings.DoubleGrip = v)
            .Text("Grip once and let go, then grip and hold: your hammer comes from anywhere")
            .Toggle("Rumble as it comes", () => Settings.CallRumble, v => Settings.CallRumble = v)
            .Toggle("Rumble as it spins", () => Settings.SpinRumble, v => Settings.SpinRumble = v);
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
            .Button("Server debug logs", "turn on or off", () => Act(0, "debug"));
    }

    private static Page HammerList()
    {
        var page = new Page("BOUND HAMMERS", _asking ? "asking the server..." : Rows.Count == 0 ? "none bound" : _note);
        foreach (var r in Rows)
        {
            var row = r;
            page.Link(row.Name, $"{row.State}, {row.Distance} m", () => Detail(row.Owner));
        }
        return page.Button("Refresh", "ask again", Ask);
    }

    private static Row Find(uint owner)
    {
        foreach (var r in Rows)
            if (r.Owner == owner) return r;
        return null;
    }

    private static Page Detail(uint owner)
    {
        var r = Find(owner);
        if (r == null) return new Page("HAMMER", "Not bound any more.").Button("Refresh", Ask);
        var page = new Page(r.Name.ToUpperInvariant(), string.IsNullOrEmpty(_note) ? r.State : _note)
            .Text("State", r.State)
            .Text("Distance", r.Distance + " m")
            .Text("At", r.At);
        if (!string.IsNullOrEmpty(r.Holder)) page.Text("Held by", r.Holder);
        if (!string.IsNullOrEmpty(r.Notes)) page.Text(r.Parked ? "Chunk" : "Notes", r.Notes);
        page.Button("Summon it", r.Parked ? "loads it, then calls it to your hand" : "to your empty hand", () => Act(owner, "summon"))
            .Button("Go to it", "teleports you there", () => Act(owner, "goto"));
        if (!r.Parked)
            page.Button("Hover", "where it is", () => Act(owner, "hover"))
                .Button("Drop", "out of any hand or bag, flight stopped", () => Act(owner, "drop"));
        return page.Link("Unbind", "asks first", () => Unbind(owner));
    }

    private static Page Unbind(uint owner)
    {
        var r = Find(owner);
        return new Page("UNBIND?", r != null ? $"{r.Name} loses their hammer for good" : "")
            .Button("Unbind it", () =>
            {
                Act(owner, "unbind");
                TabletUI.Back();
            })
            .Button("Keep it", TabletUI.Back);
    }
}
