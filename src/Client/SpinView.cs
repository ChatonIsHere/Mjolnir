using System.Collections.Generic;
using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// What spinning looks like: while a hand circles a strapped hammer, the hammer is drawn whirling round the hand on
// its strap, faster the more it's spun up. The real one stays in the hand, hidden; a copy of its meshes does the
// whirling and a cord joins it to the hand. Ours comes from our own hand (SpinInput); other players' from the server
// passing on what their games measure (Wire SpinShow), round the hand that holds it here.
internal static class SpinView
{
    private const float ShowAt = 0.2f, HideAt = 0.08f, Strap = 0.16f, Lapse = 1f;
    private static Material _rope;

    private sealed class Whirl
    {
        public Transform Top;
        public GameObject Copy;
        public LineRenderer Cord;
        public readonly List<Renderer> Hidden = new();
        public Vector3 End, Head, Side, Axis;
        public float Angle, Momentum, HeardAt;
        public bool Remote;
    }

    private static readonly Dictionary<uint, Whirl> Whirls = new();
    private static readonly List<uint> Done = new();

    // Another player's hammer, as the server says it's spun.
    public static void Heard(uint entity, float momentum, string axis)
    {
        if (!Whirls.TryGetValue(entity, out var w))
        {
            if (momentum < ShowAt) return;
            Whirls[entity] = w = new Whirl { Remote = true };
        }
        w.Momentum = momentum;
        w.HeardAt = Time.time;
        var parts = (axis ?? "").Split(',');
        if (parts.Length == 3 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
            && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
            && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
        {
            var a = new Vector3(x, y, z);
            if (a.sqrMagnitude > 0.5f) w.Axis = w.Copy == null ? a.normalized : Vector3.Slerp(w.Axis, a.normalized, 0.5f).normalized;
        }
    }

    public static void Tick()
    {
        float dt = Time.deltaTime, now = Time.time;
        // Ours.
        uint mine = SpinInput.Entity;
        if (mine != 0 && SpinInput.Hand != null)
        {
            if (!Whirls.TryGetValue(mine, out var w) && SpinInput.Momentum >= ShowAt && SpinInput.Spinning)
                Whirls[mine] = w = new Whirl { Axis = SpinInput.Normal.sqrMagnitude > 0.5f ? SpinInput.Normal : SpinInput.Hand.transform.forward };
            if (w != null && !w.Remote)
            {
                w.Momentum = SpinInput.Momentum;
                w.HeardAt = now;
                var n = SpinInput.Normal;
                if (n.sqrMagnitude > 0.5f) w.Axis = Vector3.Slerp(w.Axis, n, Mathf.Clamp01(dt * 6f)).normalized;
            }
        }
        Done.Clear();
        foreach (var pair in Whirls)
        {
            var w = pair.Value;
            var hand = w.Remote ? HolderOf(pair.Key) : pair.Key == mine ? SpinInput.Hand : null;
            if (hand == null || w.Momentum < HideAt || now - w.HeardAt > Lapse || (w.Copy == null ? !Begin(w, hand) : w.Top == null))
            {
                Done.Add(pair.Key);
                continue;
            }
            Draw(w, hand, dt);
        }
        foreach (var e in Done)
        {
            End(Whirls[e]);
            Whirls.Remove(e);
        }
    }

    public static void Clear()
    {
        foreach (var w in Whirls.Values) End(w);
        Whirls.Clear();
    }

    private static void Draw(Whirl w, Controller hand, float dt)
    {
        // One and a bit turns a second at the start, three and a half when it's full.
        w.Angle = (w.Angle + (1.2f + 2.3f * w.Momentum) * 360f * dt) % 360f;
        var pivot = hand.GripPoint != null ? hand.GripPoint.position : hand.transform.position;
        var across = Vector3.ProjectOnPlane(Mathf.Abs(Vector3.Dot(w.Axis, Vector3.up)) < 0.9f ? Vector3.up : Vector3.forward, w.Axis).normalized;
        var way = Quaternion.AngleAxis(w.Angle, w.Axis) * across;
        var turn = Quaternion.LookRotation(way, w.Axis) * Quaternion.Inverse(Quaternion.LookRotation(w.Head, w.Side));
        var end = pivot + way * Strap;
        w.Copy.transform.SetPositionAndRotation(end - turn * w.End, turn);
        w.Cord.SetPosition(0, pivot);
        w.Cord.SetPosition(1, end);
    }

    // The hand holding this hammer here (anyone's).
    private static Controller HolderOf(uint entity)
    {
        var pickup = NetworkSceneManager.Current?.GetEntity(entity)?.CommonPickup;
        if (pickup == null) return null;
        foreach (var interactor in pickup.Interactors)
            if (interactor?.Controller != null) return interactor.Controller;
        return null;
    }

    private static bool Begin(Whirl w, Controller hand)
    {
        var pickup = hand.Interactor?.InteractingWith as Pickup;
        var top = pickup?.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
        var recipe = top != null ? Recipes.Match(top) : null;
        if (recipe == null || !Recipes.Parts(top, recipe, out var head, out var handle)) return false;
        var grip = Recipes.Grip(handle);
        if (grip == null) return false;
        var t = top.transform;
        // The hammer's own frame: which way its head is, and where the strap's end of the handle is.
        var toHead = Middle(head.transform) - grip.bounds.center;
        if (toHead.sqrMagnitude < 1e-6f) return false;
        var far = grip.bounds.center - toHead.normalized * 2f;
        var end = grip.ClosestPoint(far);
        if ((end - far).sqrMagnitude < 0.0001f) end = grip.bounds.center - toHead.normalized * grip.bounds.extents.magnitude;
        w.Head = t.InverseTransformDirection(toHead).normalized;
        w.Side = Vector3.Cross(w.Head, Mathf.Abs(w.Head.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        w.End = t.InverseTransformPoint(end);
        w.Copy = new GameObject("Runeforged spin");
        foreach (var part in PartsOf(top.CraftingPart))
            foreach (var r in part.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                w.Hidden.Add(r);
                r.enabled = false;
                if (r is not MeshRenderer mr || r.GetComponent<MeshFilter>()?.sharedMesh is not { } mesh) continue;
                var piece = new GameObject(r.name);
                piece.transform.SetParent(w.Copy.transform, false);
                piece.transform.localPosition = t.InverseTransformPoint(r.transform.position);
                piece.transform.localRotation = Quaternion.Inverse(t.rotation) * r.transform.rotation;
                piece.transform.localScale = r.transform.lossyScale;
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                var copy = piece.AddComponent<MeshRenderer>();
                copy.sharedMaterials = mr.sharedMaterials;
                copy.shadowCastingMode = mr.shadowCastingMode;
            }
        _rope ??= new Material(Shader.Find("Standard") ?? Shader.Find("Sprites/Default")) { color = BoundView.RopeColour, hideFlags = HideFlags.DontUnloadUnusedAsset };
        w.Cord = new GameObject("cord").AddComponent<LineRenderer>();
        w.Cord.transform.SetParent(w.Copy.transform, false);
        w.Cord.useWorldSpace = true;
        w.Cord.sharedMaterial = _rope;
        w.Cord.positionCount = 2;
        w.Cord.startWidth = w.Cord.endWidth = 0.01f;
        w.Cord.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        w.Top = t;
        if (w.Axis.sqrMagnitude < 0.5f) w.Axis = hand.transform.forward;
        return true;
    }

    private static void End(Whirl w)
    {
        foreach (var r in w.Hidden)
            if (r != null) r.enabled = true;
        w.Hidden.Clear();
        if (w.Copy != null) Object.Destroy(w.Copy);
        w.Copy = null;
        w.Cord = null;
        w.Top = null;
    }

    // The part and everything joined onto it.
    private static IEnumerable<CraftingPart> PartsOf(CraftingPart part)
    {
        if (part == null) yield break;
        yield return part;
        foreach (var slot in part.Slots)
            foreach (var sub in PartsOf(slot.ConnectedPart))
                yield return sub;
    }

    private static Vector3 Middle(Transform part)
    {
        bool any = false;
        var box = new Bounds();
        foreach (var c in part.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger) continue;
            if (any) box.Encapsulate(c.bounds);
            else box = c.bounds;
            any = true;
        }
        return any ? box.center : part.position;
    }
}

// A call felt in the calling hand: two pulses as it sets off, then a low rumble that grows as the hammer nears, and a
// thump at the catch. A call that ends any other way (let go of, called off) goes quiet: the server says so, and the
// calling hand opening says so sooner.
internal static class CallFeel
{
    private const float Lasts = 25f, Near = 20f;
    private static uint _entity;
    private static bool _left, _on;
    private static float _start, _next;
    private static int _pulses;

    public static void Begin(uint entity, bool left)
    {
        if (!Settings.CallRumble) return;
        _entity = entity;
        _left = left;
        _start = Time.time;
        _next = _start;
        _pulses = 0;
        _on = true;
    }

    public static void Clear() => _on = false;

    // Caught on the beat: a hard thump in the hand that has it (the calling hand if it isn't in one yet).
    public static void Perfect(uint entity)
    {
        var pc = PlayerController.Current;
        if (pc == null) return;
        var hand = Holds(pc.LeftController, entity) ? pc.LeftController : Holds(pc.RightController, entity) ? pc.RightController
            : _left ? pc.LeftController : pc.RightController;
        hand?.TriggerHaptic(1f, 0.25f);
        _on = false;
    }

    private static bool Holds(Controller hand, uint entity) =>
        hand?.Interactor?.InteractingWith is Pickup p && (p.CraftingPart?.GetTopLevel()?.Pickup ?? p).Entity?.Identifier == entity;

    // The server ended the call without a catch.
    public static void End(uint entity)
    {
        if (entity == _entity) _on = false;
    }

    public static void Tick()
    {
        if (!_on) return;
        var pc = PlayerController.Current;
        var hand = pc == null ? null : _left ? pc.LeftController : pc.RightController;
        float now = Time.time;
        if (hand == null || now - _start > Lasts)
        {
            _on = false;
            return;
        }
        // Caught: a thump, and done.
        if (Holds(hand, _entity))
        {
            hand.TriggerHaptic(0.9f, 0.12f);
            _on = false;
            return;
        }
        // The calling hand opened: the call is over (the server drops it too).
        if (now - _start > 0.3f && hand.PlayerInput?.RawInput is { } input && !input.Grab.State)
        {
            _on = false;
            return;
        }
        if (now < _next) return;
        if (_pulses < 2)
        {
            hand.TriggerHaptic(0.6f, 0.07f, 60f);
            _pulses++;
            _next = now + (_pulses < 2 ? 0.18f : 0.35f);
            return;
        }
        var hammer = NetworkSceneManager.Current?.GetEntity(_entity);
        if (hammer == null)
        {
            _on = false;
            return;
        }
        var at = hand.GripPoint != null ? hand.GripPoint.position : hand.transform.position;
        float close = 1f - Mathf.Clamp01(Vector3.Distance(hammer.transform.position, at) / Near);
        hand.TriggerHaptic(0.1f + 0.65f * close * close, 0.12f, 40f);
        _next = now + 0.1f;
    }
}
