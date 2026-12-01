using System.Collections.Generic;
using Alta.Crafting;
using UnityEngine;

namespace Mjolnir;

// What spinning looks like: while the hand circles a strapped hammer, the hammer is drawn whirling round the hand on
// its strap, faster the more it's spun up. The real one stays in the hand, hidden; a copy of its meshes does the
// whirling and a cord joins it to the hand. Only in our own game (the server isn't asked anything).
internal static class SpinView
{
    private const float ShowAt = 0.2f, HideAt = 0.08f, Strap = 0.16f;
    private static uint _entity;
    private static Transform _top;
    private static GameObject _copy;
    private static LineRenderer _cord;
    private static Material _rope;
    private static readonly List<Renderer> Hidden = new();
    private static Vector3 _end, _head, _side, _axis;
    private static float _angle;

    public static void Tick()
    {
        var hand = SpinInput.Hand;
        float momentum = SpinInput.Momentum;
        if (_copy != null && (hand == null || SpinInput.Entity != _entity || momentum < HideAt || _top == null)) End();
        if (_copy == null)
        {
            if (hand == null || momentum < ShowAt || !SpinInput.Spinning || !Begin(hand, SpinInput.Entity)) return;
        }
        float dt = Time.deltaTime;
        var normal = SpinInput.Normal;
        if (normal.sqrMagnitude > 0.5f) _axis = Vector3.Slerp(_axis, normal, Mathf.Clamp01(dt * 6f)).normalized;
        // One and a bit turns a second at the start, three and a half when it's full.
        _angle = (_angle + (1.2f + 2.3f * momentum) * 360f * dt) % 360f;
        var pivot = hand.GripPoint != null ? hand.GripPoint.position : hand.transform.position;
        var across = Vector3.ProjectOnPlane(Mathf.Abs(Vector3.Dot(_axis, Vector3.up)) < 0.9f ? Vector3.up : Vector3.forward, _axis).normalized;
        var way = Quaternion.AngleAxis(_angle, _axis) * across;
        var turn = Quaternion.LookRotation(way, _axis) * Quaternion.Inverse(Quaternion.LookRotation(_head, _side));
        var end = pivot + way * Strap;
        _copy.transform.SetPositionAndRotation(end - turn * _end, turn);
        _cord.SetPosition(0, pivot);
        _cord.SetPosition(1, end);
    }

    public static void Clear() => End();

    private static bool Begin(Controller hand, uint entity)
    {
        var pickup = hand.Interactor?.InteractingWith as Pickup;
        var top = pickup?.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
        var recipe = top != null ? Recipes.Match(top) : null;
        if (recipe == null || !Recipes.Parts(top, recipe, out var head, out var handle)) return false;
        var grip = Largest(handle.transform);
        if (grip == null) return false;
        var t = top.transform;
        // The hammer's own frame: which way its head is, and where the strap's end of the handle is.
        var toHead = Middle(head.transform) - grip.bounds.center;
        if (toHead.sqrMagnitude < 1e-6f) return false;
        var far = grip.bounds.center - toHead.normalized * 2f;
        var end = grip.ClosestPoint(far);
        if ((end - far).sqrMagnitude < 0.0001f) end = grip.bounds.center - toHead.normalized * grip.bounds.extents.magnitude;
        _head = t.InverseTransformDirection(toHead).normalized;
        _side = Vector3.Cross(_head, Mathf.Abs(_head.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        _end = t.InverseTransformPoint(end);
        _copy = new GameObject("Mjolnir spin");
        Hidden.Clear();
        foreach (var part in PartsOf(top.CraftingPart))
            foreach (var r in part.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                Hidden.Add(r);
                r.enabled = false;
                if (r is not MeshRenderer mr || r.GetComponent<MeshFilter>()?.sharedMesh is not { } mesh) continue;
                var piece = new GameObject(r.name);
                piece.transform.SetParent(_copy.transform, false);
                piece.transform.localPosition = t.InverseTransformPoint(r.transform.position);
                piece.transform.localRotation = Quaternion.Inverse(t.rotation) * r.transform.rotation;
                piece.transform.localScale = r.transform.lossyScale;
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                var copy = piece.AddComponent<MeshRenderer>();
                copy.sharedMaterials = mr.sharedMaterials;
                copy.shadowCastingMode = mr.shadowCastingMode;
            }
        _rope ??= new Material(Shader.Find("Standard") ?? Shader.Find("Sprites/Default")) { color = BoundView.RopeColour, hideFlags = HideFlags.DontUnloadUnusedAsset };
        _cord = new GameObject("cord").AddComponent<LineRenderer>();
        _cord.transform.SetParent(_copy.transform, false);
        _cord.useWorldSpace = true;
        _cord.sharedMaterial = _rope;
        _cord.positionCount = 2;
        _cord.startWidth = _cord.endWidth = 0.01f;
        _cord.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _entity = entity;
        _top = t;
        _axis = SpinInput.Normal.sqrMagnitude > 0.5f ? SpinInput.Normal : hand.transform.forward;
        _angle = 0f;
        return true;
    }

    private static void End()
    {
        foreach (var r in Hidden)
            if (r != null) r.enabled = true;
        Hidden.Clear();
        if (_copy != null) Object.Destroy(_copy);
        _copy = null;
        _cord = null;
        _top = null;
        _entity = 0;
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
// thump at the catch.
internal static class CallFeel
{
    private const float Lasts = 25f, Near = 20f;
    private static uint _entity;
    private static bool _left, _on;
    private static float _start, _next;
    private static int _pulses;

    public static void Begin(uint entity, bool left)
    {
        _entity = entity;
        _left = left;
        _start = Time.time;
        _next = _start;
        _pulses = 0;
        _on = true;
    }

    public static void Clear() => _on = false;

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
        if (hand.Interactor?.InteractingWith is Pickup p && (p.CraftingPart?.GetTopLevel()?.Pickup ?? p).Entity?.Identifier == _entity)
        {
            hand.TriggerHaptic(0.9f, 0.12f);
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
