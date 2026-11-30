using System.Collections.Generic;
using System.Globalization;
using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// Bound hammers here, from the server's State messages: each gets the scorched knot on its head, glowing with
// Thor's charge, and a tassel if it has one. All drawn as children of the hammer, so they go with it.
internal static class BoundView
{
    private const float ForgetSeconds = 25f;
    private static readonly Color RopeColour = new(0.52f, 0.4f, 0.27f, 1f);
    private static readonly Color ChargeGlow = new(0.45f, 0.75f, 1f, 1f);

    private sealed class Seen
    {
        public uint Flags;
        public float At;
        public Transform Head;
        public Decal[] Marks;
        public GameObject Tassel;
        public float Glow;
    }

    private static readonly Dictionary<uint, Seen> Known = new();
    private static readonly List<uint> Gone = new();
    private static float _nextLook;
    private static Material _rope;

    public static bool IsTrueMjolnir(uint entity) => Known.TryGetValue(entity, out var s) && (s.Flags & (uint)HammerFlags.TrueMjolnir) != 0;

    // Our own Stormbreaker, if we have one here.
    public static uint MyStormbreaker()
    {
        const uint mine = (uint)(HammerFlags.Stormbreaker | HammerFlags.Yours);
        foreach (var pair in Known)
            if ((pair.Value.Flags & mine) == mine) return pair.Key;
        return 0;
    }

    public static void Set(uint entity, bool on, uint flags)
    {
        if (!on)
        {
            if (Known.TryGetValue(entity, out var old)) Undraw(old);
            Known.Remove(entity);
            return;
        }
        if (!Known.TryGetValue(entity, out var s))
        {
            Known[entity] = s = new Seen();
            Core.Log.Msg($"Bound hammer {entity} here (flags {flags}).");
        }
        if (s.Flags != flags && s.Tassel != null)
        {
            Object.Destroy(s.Tassel);
            s.Tassel = null;
        }
        s.Flags = flags;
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
        if (s.Head != null && (s.Marks != null || Headless) && (s.Tassel != null || (s.Flags & (uint)HammerFlags.Tassel) == 0)) return;
        var pickup = NetworkSceneManager.Current?.GetEntity(entity)?.CommonPickup;
        var recipe = pickup != null ? Recipes.Match(pickup) : null;
        if (recipe == null || !Recipes.Parts(pickup, recipe, out var head, out var handle)) return;
        if (s.Head != head.transform)
        {
            Undraw(s);
            s.Head = head.transform;
        }
        var grip = Largest(handle.transform);
        if (grip == null) return;
        var toHand = grip.bounds.center - head.transform.position;
        if (s.Marks == null && !Headless)
        {
            Core.Guard("scorch marks", () => s.Marks = Decals.ScorchSides(head.transform, toHand.normalized));
            Core.Log.Msg(s.Marks != null ? $"Knot on {entity}: {s.Marks.Length} mark(s) on {head.name}." : $"No knot on {entity}: no mesh found on {head.name}.");
            if (s.Marks != null && s.Glow > 0f) Charge(entity, s.Glow);
        }
        if (s.Tassel == null && (s.Flags & (uint)HammerFlags.Tassel) != 0) s.Tassel = TasselOn(handle.transform, grip, toHand.normalized);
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

    private static Collider Largest(Transform t)
    {
        Collider best = null;
        float size = 0f;
        foreach (var c in t.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger) continue;
            float s = c.bounds.size.sqrMagnitude;
            if (s > size)
            {
                best = c;
                size = s;
            }
        }
        return best;
    }

    // A loop of rope round the hand end of the handle, with three short strands hanging from it.
    private static GameObject TasselOn(Transform handle, Collider grip, Vector3 toHand)
    {
        var b = grip.bounds;
        float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(toHand.x), Mathf.Abs(toHand.y), Mathf.Abs(toHand.z))));
        var end = b.center + toHand * (half * 0.85f);
        var go = new GameObject("Mjolnir tassel");
        go.transform.SetParent(handle, false);
        go.transform.position = end;
        go.transform.rotation = Quaternion.LookRotation(toHand);
        _rope ??= new Material(Shader.Find("Standard") ?? Shader.Find("Sprites/Default")) { color = RopeColour, hideFlags = HideFlags.DontUnloadUnusedAsset };
        const float radius = 0.022f;
        var ring = Line(go, "loop", 0.012f, 13);
        for (int i = 0; i < 13; i++)
        {
            float a = i / 12f * Mathf.PI * 2f;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
        }
        for (int k = 0; k < 3; k++)
        {
            float a = (k / 3f + 0.08f) * Mathf.PI * 2f;
            var strand = Line(go, "strand", 0.008f, 4);
            var start = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
            for (int i = 0; i < 4; i++)
            {
                float t = i / 3f;
                strand.SetPosition(i, start * (1f + 0.6f * t) + Vector3.forward * (0.09f + 0.02f * k) * t);
            }
        }
        return go;
    }

    private static LineRenderer Line(GameObject parent, string name, float width, int points)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.sharedMaterial = _rope;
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
                float pull = c?.PlayerInput?.RawInput?.SecondaryAxis ?? 0f;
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
        if (_firing != 0 && (holding != _firing || trigger < Up))
        {
            Wire.SendToServer(me, WireKind.Fire, _firing, false);
            _firing = 0;
        }
        if (_firing == 0 && holding != 0 && trigger > Down)
        {
            _firing = holding;
            Wire.SendToServer(me, WireKind.Fire, holding, true);
        }
    }

    public static void Clear() => _firing = 0;
}

// The true Mjolnir's stream, as the server aims it: a bolt from the head to the creature (or point), sparks there.
internal static class StreamView
{
    private const float Lapse = 0.5f;

    private sealed class Aim
    {
        public uint Target;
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
        var p = (text ?? "").Split(',');
        var ci = CultureInfo.InvariantCulture;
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
        }
        foreach (var id in Gone)
        {
            Streams.Remove(id);
            Lightning.StopArc(id);
        }
        Gone.Clear();
    }

    public static void Clear()
    {
        foreach (var id in Streams.Keys) Lightning.StopArc(id);
        Streams.Clear();
    }

    private static bool End(Aim a, out Vector3 to)
    {
        to = a.Point;
        if (a.Target == 0) return true;
        var e = NetworkSceneManager.Current?.GetEntity(a.Target);
        if (e == null) return false;
        var c = e.GetComponentInChildren<Collider>();
        to = c != null ? c.bounds.center : e.transform.position + Vector3.up * 0.8f;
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
