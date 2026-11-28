using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// Steering around things for a hammer with somewhere to be: a sphere cast along the way it wants to go, and if
// anything but its goal is in the way, the clear direction nearest to it from a cone fanning out around that line.
// Boxed in, it goes up and over. A detour is kept for a moment so it doesn't twitch between two ways round.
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

    private static int Mask(int layer)
    {
        if (Masks[layer] != -1) return Masks[layer];
        int mask = 0;
        for (int i = 0; i < 32; i++)
            if (!Physics.GetIgnoreLayerCollision(layer, i)) mask |= 1 << i;
        return Masks[layer] = mask;
    }

    // Which way to fly toward goal, and how clear that way is (1 open, lower when it had to turn: fly slower).
    public static Vector3 Direction(Bound b, Vector3 pos, Vector3 goal, NetworkEntity goalRoot, out float clearance)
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

    // Nothing but the hammer itself, its goal or the player it's flying to within that distance.
    private static bool Clear(Bound b, Vector3 pos, Vector3 direction, float distance, int mask, NetworkEntity goalRoot,
        out float blocked)
    {
        blocked = distance;
        if (!Physics.SphereCast(pos, Radius, direction, out var hit, distance, mask, QueryTriggerInteraction.Ignore)) return true;
        blocked = hit.distance;
        if (hit.rigidbody != null && hit.rigidbody == b.Body) return true;
        var entity = hit.collider.GetComponentInParent<NetworkEntity>();
        var root = entity != null ? entity.PrefabRoot : null;
        return root != null && goalRoot != null && root == goalRoot;
    }
}
