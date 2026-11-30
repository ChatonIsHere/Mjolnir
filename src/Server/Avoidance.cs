using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// Steering around things for a hammer with somewhere to be: a sphere cast along the way it wants to go, and if
// anything but its goal is in the way, the clear direction nearest to it from a cone fanning out around that line.
// Boxed in, it goes up and over. A detour is kept for a moment so it doesn't twitch between two ways round. On top,
// a gentle push away from what's close below and to the sides keeps it off the ground and clear of walls.
internal static class Avoidance
{
    private const float Radius = 0.2f;
    private const float LookSeconds = 0.4f;
    private const float MinLook = 3f;
    private const float CommitSeconds = 0.25f;
    private const int Around = 8;
    private static readonly float[] Angles = { 20f, 40f, 60f, 90f, 120f, 150f };
    // What each layer collides with, from the physics matrix: the hammer swerves around exactly what it would hit.
    private static readonly int[] Masks = NewMasks();

    private static int[] NewMasks()
    {
        var m = new int[32];
        for (int i = 0; i < 32; i++) m[i] = -1;
        return m;
    }

    // What this hammer would collide with.
    public static int SolidFor(Bound b) => Mask(b.Pickup.gameObject.layer);
    public static int SolidFor(int layer) => Mask(layer);

    private static int Mask(int layer)
    {
        if (Masks[layer] != -1) return Masks[layer];
        int mask = 0;
        for (int i = 0; i < 32; i++)
            if (!Physics.GetIgnoreLayerCollision(layer, i)) mask |= 1 << i;
        return Masks[layer] = mask;
    }

    // Pushed off what's close below and to either side, so it flies past and around things instead of skimming them.
    private const float RepelMeters = 2f;
    private const float RepelStrength = 0.8f;

    public static Vector3 Direction(Bound b, Vector3 pos, Vector3 goal, NetworkEntity goalRoot, out float clearance)
    {
        var way = Steer(b, pos, goal, goalRoot, out clearance);
        float distance = (goal - pos).magnitude;
        // Full push far out, none in the last 3 m, so it still meets the hand or a low target.
        float fade = Mathf.Clamp01((distance - 3f) / 5f);
        if (fade <= 0f || way.sqrMagnitude < 0.0001f) return way;
        var push = Repel(b, pos, way, goalRoot) * (RepelStrength * fade);
        return push.sqrMagnitude > 0f ? (way + push).normalized : way;
    }

    // Away from whatever is within RepelMeters below, left or right of the way it's going: stronger the closer.
    private static Vector3 Repel(Bound b, Vector3 pos, Vector3 way, NetworkEntity goalRoot)
    {
        int mask = Mask(b.Pickup.gameObject.layer);
        var side = Vector3.Cross(Vector3.up, way);
        if (side.sqrMagnitude < 0.0001f) side = Vector3.right;
        side.Normalize();
        var push = Vector3.zero;
        push += Away(b, pos, Vector3.down, mask, goalRoot);
        push += Away(b, pos, side, mask, goalRoot);
        push += Away(b, pos, -side, mask, goalRoot);
        return push;
    }

    private static Vector3 Away(Bound b, Vector3 pos, Vector3 direction, int mask, NetworkEntity goalRoot)
    {
        if (!Physics.Raycast(pos, direction, out var hit, RepelMeters, mask, QueryTriggerInteraction.Ignore)) return Vector3.zero;
        if (hit.rigidbody != null && hit.rigidbody == b.Body) return Vector3.zero;
        var entity = hit.collider.GetComponentInParent<NetworkEntity>();
        if (entity != null && goalRoot != null && entity.PrefabRoot == goalRoot) return Vector3.zero;
        return -direction * (1f - hit.distance / RepelMeters);
    }

    // Which way to fly toward goal, and how clear that way is (1 open, lower when it had to turn: fly slower).
    private static Vector3 Steer(Bound b, Vector3 pos, Vector3 goal, NetworkEntity goalRoot, out float clearance)
    {
        clearance = 1f;
        var to = goal - pos;
        float distance = to.magnitude;
        if (distance < 0.01f) return Vector3.zero;
        var straight = to / distance;
        float look = Mathf.Max(MinLook, b.Body.velocity.magnitude * LookSeconds);
        int mask = Mask(b.Pickup.gameObject.layer);

        if (Clear(b, pos, straight, Mathf.Min(look, distance), mask, goalRoot, out float blocked))
        {
            b.DetourUntil = 0f;
            return straight;
        }
        clearance = Mathf.Clamp01(blocked / look);
        if (Time.time < b.DetourUntil && Clear(b, pos, b.Detour, look, mask, goalRoot, out _)) return b.Detour;

        var side = Vector3.Cross(straight, Vector3.up);
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(straight, Vector3.right);
        side.Normalize();
        foreach (float angle in Angles)
        {
            for (int k = 0; k < Around; k++)
            {
                var axis = Quaternion.AngleAxis(k * (360f / Around), straight) * side;
                var candidate = Quaternion.AngleAxis(angle, axis) * straight;
                if (!Clear(b, pos, candidate, look, mask, goalRoot, out _)) continue;
                b.Detour = candidate;
                b.DetourUntil = Time.time + CommitSeconds;
                return candidate;
            }
        }
        b.Detour = Vector3.up;
        b.DetourUntil = Time.time + CommitSeconds;
        return Vector3.up;
    }

    private const float BackOff = 0.3f;
    private static readonly RaycastHit[] Hits = new RaycastHit[16];

    // Nothing but the hammer itself, its goal or the player it's flying to within that distance. The cast starts a
    // little behind the hammer: one that starts against a wall doesn't see the wall, and the hammer would push into it.
    private static bool Clear(Bound b, Vector3 pos, Vector3 direction, float distance, int mask, NetworkEntity goalRoot,
        out float blocked)
    {
        blocked = distance;
        int n = Physics.SphereCastNonAlloc(pos - direction * BackOff, Radius, direction, Hits, distance + BackOff, mask,
            QueryTriggerInteraction.Ignore);
        bool clear = true;
        for (int i = 0; i < n; i++)
        {
            var hit = Hits[i];
            Hits[i] = default;
            if (hit.collider == null || (hit.rigidbody != null && hit.rigidbody == b.Body)) continue;
            var entity = hit.collider.GetComponentInParent<NetworkEntity>();
            var root = entity != null ? entity.PrefabRoot : null;
            if (root != null && goalRoot != null && root == goalRoot) continue;
            float at = Mathf.Max(0f, hit.distance - BackOff);
            if (at < blocked) blocked = at;
            clear = false;
        }
        return clear;
    }
}
