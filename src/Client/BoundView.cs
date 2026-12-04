using System.Collections.Generic;
using System.Globalization;
using Alta.Crafting;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// Bound hammers here, from the server's State messages: the true Mjolnir gets the scorched knot on its head, glowing
// with its charge, and a tassel if it has one (every magic item's runes are MagicView's). All drawn as children of the hammer, so they go with it.
internal static class BoundView
{
    private const float ForgetSeconds = 25f;
    internal static readonly Color RopeColour = new(0.52f, 0.4f, 0.27f, 1f);
    private static readonly Color ChargeGlow = new(0.45f, 0.75f, 1f, 1f);

    private sealed class Seen
    {
        public uint Flags;
        public float At;
        public Transform Head;
        public Decal[] Marks;
        public GameObject Tassel;
        public uint Wrap;
        public float Glow;
    }

    private static readonly Dictionary<uint, Seen> Known = new();
    private static readonly List<uint> Gone = new();
    private static float _nextLook;
    private static Material _rope;

    public static bool IsBound(uint entity) => Known.ContainsKey(entity);

    public static bool IsTrueMjolnir(uint entity) => Known.TryGetValue(entity, out var s) && (s.Flags & (uint)HammerFlags.TrueMjolnir) != 0;

    // Ours and strapped (it can be spun by the strap).
    public static bool IsMineStrapped(uint entity)
    {
        const uint want = (uint)(HammerFlags.Tassel | HammerFlags.Yours);
        return Known.TryGetValue(entity, out var s) && (s.Flags & want) == want;
    }

    // Our own strapped hammer, and the server says we have Stormrider.
    public static bool CanRide(uint entity)
    {
        const uint want = (uint)(HammerFlags.Tassel | HammerFlags.Yours | HammerFlags.Rider);
        return Known.TryGetValue(entity, out var s) && (s.Flags & want) == want;
    }

    // Our own Stormbreaker, if we have one here.
    // Ours, with no tassel yet.
    public static bool IsMineUnstrapped(uint entity) =>
        Known.TryGetValue(entity, out var s) && (s.Flags & (uint)(HammerFlags.Tassel | HammerFlags.Yours)) == (uint)HammerFlags.Yours;

    public static uint MyStormbreaker()
    {
        const uint mine = (uint)(HammerFlags.Stormbreaker | HammerFlags.Yours);
        foreach (var pair in Known)
            if ((pair.Value.Flags & mine) == mine) return pair.Key;
        return 0;
    }

    public static void Set(uint entity, bool on, uint flags, uint wrap = 0)
    {
        if (!on)
        {
            if (Known.TryGetValue(entity, out var old)) Undraw(old);
            Known.Remove(entity);
            return;
        }
        bool seen = Known.TryGetValue(entity, out var s);
        if (!seen) Known[entity] = s = new Seen();
        if (!seen || s.Flags != flags) Core.Log.Msg($"Bound hammer {entity} here (flags {(HammerFlags)flags}).");
        // The knot is the true Mjolnir's alone.
        if (((s.Flags ^ flags) & (uint)HammerFlags.TrueMjolnir) != 0 && s.Marks != null)
        {
            foreach (var m in s.Marks)
                if (m != null) m.Remove();
            s.Marks = null;
        }
        if ((s.Flags != flags || s.Wrap != wrap) && s.Tassel != null)
        {
            Object.Destroy(s.Tassel);
            s.Tassel = null;
        }
        s.Flags = flags;
        s.Wrap = wrap;
        s.At = Time.time;
        Draw(entity, s);
    }

    // Thor's charge (0-1) on a hammer: its marks glow with it.
    public static void Charge(uint entity, float level)
    {
        if (!Known.TryGetValue(entity, out var s)) return;
        s.Glow = level;
        if (s.Marks == null) return;
        foreach (var m in s.Marks)
            if (m != null) m.Glow(ChargeGlow, level);
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _nextLook || Known.Count == 0) return;
        _nextLook = now + 1f;
        Gone.Clear();
        foreach (var pair in Known)
        {
            if (now - pair.Value.At > ForgetSeconds) Gone.Add(pair.Key);
            else Draw(pair.Key, pair.Value);
        }
        foreach (var id in Gone)
        {
            Undraw(Known[id]);
            Known.Remove(id);
        }
        Gone.Clear();
    }

    public static void Clear()
    {
        foreach (var s in Known.Values) Undraw(s);
        Known.Clear();
    }

    // Whatever it's missing, if the hammer is here now (and again if it was unloaded and has come back).
    private static void Draw(uint entity, Seen s)
    {
        bool knot = (s.Flags & (uint)HammerFlags.TrueMjolnir) != 0;
        if (s.Head != null && (s.Marks != null || Headless || !knot) && (s.Tassel != null || (s.Flags & (uint)HammerFlags.Tassel) == 0)) return;
        var pickup = NetworkSceneManager.Current?.GetEntity(entity)?.CommonPickup;
        var recipe = pickup != null ? Recipes.Match(pickup) : null;
        if (recipe == null || !Recipes.Parts(pickup, recipe, out var head, out var handle)) return;
        if (s.Head != head.transform)
        {
            Undraw(s);
            s.Head = head.transform;
        }
        var grip = Recipes.Grip(handle);
        if (grip == null) return;
        var toHand = grip.bounds.center - head.transform.position;
        if (s.Marks == null && !Headless && knot)
        {
            Core.Guard("scorch marks", () => s.Marks = Decals.ScorchSides(head.transform, toHand.normalized));
            Core.Log.Msg(s.Marks != null ? $"Scorch marks on {entity}: {s.Marks.Length} on {head.name}." : $"No scorch marks on {entity}: no mesh found on {head.name}.");
            if (s.Marks != null && s.Glow > 0f) Charge(entity, s.Glow);
        }
        if (s.Tassel == null && (s.Flags & (uint)HammerFlags.Tassel) != 0) s.Tassel = TasselOn(head, handle, grip, Rope(s.Wrap), Recipes.IsLeather(Material(s.Wrap)));
    }

    private static void Undraw(Seen s)
    {
        if (s.Marks != null)
            foreach (var m in s.Marks)
                if (m != null) m.Remove();
        s.Marks = null;
        if (s.Tassel != null) Object.Destroy(s.Tassel);
        s.Tassel = null;
        s.Head = null;
    }

    private static bool Headless => Application.isBatchMode;

    // A wrist strap: rope wound round the end of the handle, and a long loop hanging from it.
    // The wrap's look: plain rope, or the colour of the (dyed) rope it was tied from.
    private static readonly Dictionary<uint, Material> Ropes = new();

    private static Material Rope(uint wrap)
    {
        _rope ??= new Material(Shader.Find("Standard") ?? Shader.Find("Sprites/Default")) { color = RopeColour, hideFlags = HideFlags.DontUnloadUnusedAsset };
        if (wrap == 0) return _rope;
        if (Ropes.TryGetValue(wrap, out var known)) return known;
        var colour = RopeColour;
        Core.Guard("wrap colour", () =>
        {
            foreach (var m in PhysicalMaterial.All)
            {
                if (m == null || (uint)m.Hash != wrap) continue;
                var look = m.GetMaterial(PhysicalMaterialChannel.A);
                if (look != null && Tint(look, out var tint)) colour = tint;
                break;
            }
        });
        var made = colour == RopeColour ? _rope : new Material(_rope) { color = colour, hideFlags = HideFlags.DontUnloadUnusedAsset };
        Ropes[wrap] = made;
        return made;
    }

    // The colour a material shows: the average of its colour channels (the game's cloth and rope have up to three).
    private static bool Tint(Material look, out Color tint)
    {
        tint = default;
        int n = 0;
        foreach (var name in TintNames)
        {
            if (!look.HasProperty(name)) continue;
            tint += look.GetColor(name);
            n++;
        }
        if (n == 0) return false;
        tint /= n;
        tint.a = 1f;
        return true;
    }

    private static readonly string[] TintNames = { "_Color", "_Color1", "_Color2" };

    private static PhysicalMaterial Material(uint hash)
    {
        if (hash == 0) return null;
        foreach (var m in PhysicalMaterial.All)
            if (m != null && (uint)m.Hash == hash) return m;
        return null;
    }

    // A tassel: rope wound round the handle's end and a loop hanging from it. Tied from leather strips: a wrap wound
    // down the grip instead, with no loop.
    private static GameObject TasselOn(CraftingPart headPart, CraftingPart handlePart, Collider grip, Material rope, bool leather)
    {
        // The end of the handle away from the head (where the server ties it), and how thick the grip is there.
        var end = Recipes.Pommel(headPart, handlePart, grip);
        var toHand = (end - Recipes.Middle(headPart)).normalized;
        var handle = handlePart.transform;
        var side = Vector3.Cross(toHand, Mathf.Abs(toHand.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        var probe = end - toHand * 0.03f + side * 0.2f;
        var touch = grip.ClosestPoint(probe);
        float radius = ((touch - probe).sqrMagnitude < 0.0001f ? 0.018f : Mathf.Clamp(0.2f - Vector3.Distance(probe, touch), 0.008f, 0.04f)) + 0.003f;
        var go = new GameObject("Runeforged tassel");
        go.transform.SetParent(handle, false);
        go.transform.position = end - toHand * 0.03f;
        go.transform.rotation = Quaternion.LookRotation(toHand);
        if (leather)
        {
            // Strips wound down the grip, a turn every 2.5 cm, over most of the way from the end toward the head.
            float length = Mathf.Clamp(Vector3.Distance(end, Recipes.Middle(headPart)) * 0.55f, 0.06f, 0.3f);
            float turns = length / 0.025f;
            int points = Mathf.Clamp(Mathf.CeilToInt(turns * 12f), 24, 200);
            var strips = Line(go, "wrap", 0.012f, points, rope);
            for (int i = 0; i < points; i++)
            {
                float t = i / (points - 1f), a = t * Mathf.PI * 2f * turns;
                strips.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0.015f - t * length));
            }
            return go;
        }
        const int wrapPoints = 31;
        var wrap = Line(go, "wrap", 0.008f, wrapPoints, rope);
        for (int i = 0; i < wrapPoints; i++)
        {
            float t = i / (wrapPoints - 1f), a = t * Mathf.PI * 2f * 2.5f;
            wrap.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, (t - 0.5f) * 0.03f));
        }
        var loop = Line(go, "loop", 0.009f, Strap.Points, rope);
        loop.useWorldSpace = true;
        go.AddComponent<Strap>().Set(loop, new Vector3(0f, -radius, 0.012f));
        return go;
    }

    // The strap's loop, hanging from the wrap and swinging a little behind the handle's moves.
    private sealed class Strap : MonoBehaviour
    {
        public const int Points = 25;
        private const float Length = 0.16f, Width = 0.035f;
        private LineRenderer _line;
        private Vector3 _from, _hang = Vector3.down;

        public void Set(LineRenderer line, Vector3 from)
        {
            _line = line;
            _from = from;
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (_line == null) return;
            var t = transform;
            var top = t.TransformPoint(_from);
            // Mostly down, a little out past the end of the handle; it lags so a swing shows.
            var goal = (Vector3.down + t.forward * 0.35f).normalized;
            _hang = Vector3.Slerp(_hang, goal, Mathf.Clamp01(Time.deltaTime * 6f)).normalized;
            var across = Vector3.Cross(_hang, t.right).sqrMagnitude > 0.01f ? t.right : t.up;
            across = Vector3.ProjectOnPlane(across, _hang).normalized;
            // A teardrop: pointed where it's tied, round at the bottom.
            for (int i = 0; i < Points; i++)
            {
                float a = i / (Points - 1f) * Mathf.PI * 2f;
                float x = Width * Mathf.Sin(a) * Mathf.Sin(a * 0.5f), y = Length * (1f - Mathf.Cos(a)) * 0.5f;
                _line.SetPosition(i, top + across * x + _hang * y);
            }
        }
    }

    private static LineRenderer Line(GameObject parent, string name, float width, int points, Material rope)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.sharedMaterial = rope;
        line.positionCount = points;
        line.startWidth = line.endWidth = width;
        line.numCapVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return line;
    }
}

// The true Mjolnir's trigger: down or up on the hand holding it, told to the server, which decides the rest.
internal static class FireInput
{
    private const float Down = 0.6f, Up = 0.4f;
    private static uint _firing;

    public static void Tick()
    {
        var pc = PlayerController.Current;
        var me = pc != null ? pc.NetworkPlayer : null;
        uint holding = 0;
        float trigger = 0f;
        uint storm = BoundView.MyStormbreaker();
        if (me != null)
            foreach (var c in new[] { pc.RightController, pc.LeftController })
            {
                float pull = Pull(c);
                if (c?.Interactor?.InteractingWith is not Pickup p)
                {
                    // An empty hand calls our Stormbreaker's Bifrost (the server checks it's out of our hands).
                    if (storm != 0 && c != null && pull > trigger)
                    {
                        holding = storm;
                        trigger = pull;
                    }
                    continue;
                }
                var top = p.CraftingPart?.GetTopLevel()?.Pickup ?? p;
                if (top.Entity == null) continue;
                if (top.Entity.Identifier == storm) storm = 0;
                if (!BoundView.IsTrueMjolnir(top.Entity.Identifier)) continue;
                holding = top.Entity.Identifier;
                trigger = Mathf.Max(trigger, pull);
            }
        // Which input is the trigger on this player's controllers: while they hold the true Mjolnir, once a second.
        if (holding != 0 && holding != storm && Time.time >= _nextLog)
        {
            _nextLog = Time.time + 1f;
            Core.Log.Msg($"Holding the true Mjolnir. Left {Inputs(pc.LeftController)}; right {Inputs(pc.RightController)}.");
        }
        if (_firing != 0 && (holding != _firing || trigger < Up))
        {
            Wire.SendToServer(me, WireKind.Fire, _firing, false);
            _firing = 0;
        }
        if (_firing == 0 && holding != 0 && trigger > Down)
        {
            _firing = holding;
            Wire.SendToServer(me, WireKind.Fire, holding, true);
            Core.Log.Msg($"Trigger pulled on {holding}{(holding == BoundView.MyStormbreaker() ? " (Stormbreaker)" : "")}.");
        }
    }

    public static void Clear() => _firing = 0;

    // How far the trigger is pulled. OpenXR gives the axis; through SteamVR (OpenVR) the game binds no axis, and a pull
    // only shows as the grab-assist button, which every controller binds to the trigger.
    private static float Pull(Controller c)
    {
        var i = c?.PlayerInput?.RawInput;
        if (i == null) return 0f;
        return Mathf.Max(i.SecondaryAxis, i.GrabAssist.State ? 1f : 0f);
    }

    private static float _nextLog;

    private static string Inputs(Controller c)
    {
        var i = c?.PlayerInput?.RawInput;
        return i == null ? "none" : $"trigger {i.SecondaryAxis:F2}, grip {i.GrabAxis:F2}, strength {i.GrabStrength:F2}, grab {i.Grab.State}, assist {i.GrabAssist.State}, hard {i.HardGrab.State}";
    }
}

// The true Mjolnir's stream, as the server aims it: a bolt from the head to the creature (or point), sparks there.
internal static class StreamView
{
    private const float Lapse = 0.5f;

    private sealed class Aim
    {
        // What it streams to, and (Mjolnir rank II) the second creature it forks on to from there.
        public uint Target, Fork;
        public Vector3 Point;
        public float At;
    }

    private static readonly Dictionary<uint, Aim> Streams = new();
    private static readonly List<uint> Gone = new();

    public static void Set(uint hammer, bool on, string text)
    {
        if (!on)
        {
            Streams.Remove(hammer);
            Lightning.StopArc(hammer);
            return;
        }
        if (!Streams.TryGetValue(hammer, out var a)) Streams[hammer] = a = new Aim();
        a.At = Time.time;
        a.Target = 0;
        a.Fork = 0;
        var ci = CultureInfo.InvariantCulture;
        var both = (text ?? "").Split('|');
        if (both.Length == 2)
        {
            text = both[0];
            uint.TryParse(both[1], NumberStyles.Integer, ci, out a.Fork);
        }
        var p = (text ?? "").Split(',');
        if (p.Length == 3 && float.TryParse(p[0], NumberStyles.Float, ci, out float x) && float.TryParse(p[1], NumberStyles.Float, ci, out float y)
            && float.TryParse(p[2], NumberStyles.Float, ci, out float z))
            a.Point = new Vector3(x, y, z);
        else if (uint.TryParse(text, NumberStyles.Integer, ci, out uint id)) a.Target = id;
        if (End(a, out var to)) Lightning.Shock(to);
    }

    public static void Tick()
    {
        if (Streams.Count == 0) return;
        float now = Time.time;
        Gone.Clear();
        foreach (var pair in Streams)
        {
            var head = Heads.Of(pair.Key);
            if (now - pair.Value.At > Lapse || head == null || !End(pair.Value, out var to))
            {
                Gone.Add(pair.Key);
                continue;
            }
            Lightning.Arc(pair.Key, head.position, to);
            if (pair.Value.Fork != 0 && At(pair.Value.Fork, out var fork)) Lightning.Arc(ForkKey(pair.Key), to, fork);
            else Lightning.StopArc(ForkKey(pair.Key));
        }
        foreach (var id in Gone)
        {
            Streams.Remove(id);
            Lightning.StopArc(id);
            Lightning.StopArc(ForkKey(id));
        }
        Gone.Clear();
    }

    public static void Clear()
    {
        foreach (var id in Streams.Keys)
        {
            Lightning.StopArc(id);
            Lightning.StopArc(ForkKey(id));
        }
        Streams.Clear();
    }

    private static uint ForkKey(uint hammer) => hammer ^ 0x20000000u;

    private static bool End(Aim a, out Vector3 to)
    {
        to = a.Point;
        return a.Target == 0 || At(a.Target, out to);
    }

    private static bool At(uint entity, out Vector3 at)
    {
        at = default;
        var e = NetworkSceneManager.Current?.GetEntity(entity);
        if (e == null) return false;
        var c = e.GetComponentInChildren<Collider>();
        at = c != null ? c.bounds.center : e.transform.position + Vector3.up * 0.8f;
        return true;
    }
}

// Stormbreaker's chain lightning: a bolt from the sky onto the first, then arcs leaping from each to the next.
internal static class ChainView
{
    private const float Seconds = 0.45f;

    private sealed class Link
    {
        public uint Key;
        public Vector3 From, To;
        public float Ends;
    }

    private static readonly List<Link> Links = new();

    public static void Set(uint hammer, string text)
    {
        var ids = (text ?? "").Split(',');
        Vector3? last = null;
        float ends = Time.time + Seconds;
        for (int i = 0; i < ids.Length && i < 12; i++)
        {
            if (!uint.TryParse(ids[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id)) continue;
            var e = NetworkSceneManager.Current?.GetEntity(id);
            if (e == null) continue;
            var c = e.GetComponentInChildren<Collider>();
            var at = c != null ? c.bounds.center : e.transform.position + Vector3.up * 0.8f;
            if (last == null)
            {
                if (Sky.Open(at)) Lightning.Strike(at);
            }
            else Links.Add(new Link { Key = hammer * 16u + (uint)i + 0x40000000u, From = last.Value, To = at, Ends = ends });
            Lightning.Shock(at);
            last = at;
        }
    }

    // Two hammers sharing their charge: an arc head to head, sparks and a crack at both.
    public static void Share(uint hammer, string other)
    {
        if (!uint.TryParse(other, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id)
            || Heads.Of(hammer) is not { } a || Heads.Of(id) is not { } b) return;
        Links.Add(new Link { Key = hammer * 16u + 15u + 0x40000000u, From = a.position, To = b.position, Ends = Time.time + Seconds });
        Lightning.Shock(a.position);
        Lightning.Shock(b.position);
        Sounds.At(SoundEffect.StingerCast, a.position, a.gameObject);
    }

    // The storm brought down by the true Mjolnir: a bolt from the sky onto each (the server checked the sky).
    public static void Storm(string text)
    {
        var ids = (text ?? "").Split(',');
        for (int i = 0; i < ids.Length && i < 6; i++)
        {
            if (!uint.TryParse(ids[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id)) continue;
            var e = NetworkSceneManager.Current?.GetEntity(id);
            if (e == null) continue;
            var c = e.GetComponentInChildren<Collider>();
            var at = c != null ? c.bounds.center : e.transform.position + Vector3.up * 0.8f;
            Lightning.Strike(at);
            Lightning.Shock(at);
            if (i == 0) Sounds.At(SoundEffect.HugeExplosion, at, e.gameObject);
        }
    }

    public static void Tick()
    {
        if (Links.Count == 0) return;
        float now = Time.time;
        for (int i = Links.Count - 1; i >= 0; i--)
        {
            var l = Links[i];
            if (now >= l.Ends)
            {
                Lightning.StopArc(l.Key);
                Links.RemoveAt(i);
            }
            else Lightning.Arc(l.Key, l.From, l.To);
        }
    }

    public static void Clear()
    {
        foreach (var l in Links) Lightning.StopArc(l.Key);
        Links.Clear();
    }
}
