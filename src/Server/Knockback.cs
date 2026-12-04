using System.Collections.Generic;
using System.Globalization;
using Alta.Intelligence;
using Alta.Networking;
using Alta.Pathfinding;
using UnityEngine;

namespace Runeforged;

// Heavy hammers knock what they hit back, by weight (metals included), less for big creatures. Creatures slide on
// the server with their walker held, stopping at walls and ledges; players (PvP) are moved by their own game.
internal static class Knockback
{
    // About a person: anything this size or smaller takes the full push; twice as big, half.
    private const float PersonMeters = 2f;
    private const float LedgeMeters = 1.5f;
    private const float Radius = 0.3f;

    private sealed class Slide
    {
        public Transform Root;
        public Walker Walker;
        public float Power;
        public Vector3 From, To;
        public float Start, End;
    }

    private static readonly Dictionary<Transform, Slide> Slides = new();
    private static readonly List<Transform> Done = new();
    private static readonly RaycastHit[] Hits = new RaycastHit[16];

    public static int Count => Slides.Count;

    // How far this hammer knocks a person-sized creature.
    public static float Meters(Bound b) => Config.KnockbackMeters
        * Mathf.Clamp01((b.Weight - Config.KnockbackFromWeight) / Mathf.Max(0.01f, Config.KnockbackFullWeight - Config.KnockbackFromWeight));

    // Pushes what was hit this far along this way (flat), less if it's big. Players only with PvP on, never the
    // hammer's own people.
    public static void Push(Bound b, NetworkEntity target, Vector3 way, float meters)
    {
        way.y = 0f;
        if (target == null || meters < 0.1f || way.sqrMagnitude < 0.0001f) return;
        way.Normalize();
        var root = target.PrefabRoot ?? target;
        if (root.GetComponentInChildren<PlayerController>() is { } pc)
        {
            var player = pc.NetworkPlayer;
            if (!Targets.Pvp || player?.UserInfo == null || b.Spares(player.UserInfo.Identifier) || !Recall.Playing(player)) return;
            var move = Clear(pc.transform, pc.PlayerFeetPosition, way, meters, pc.gameObject.layer) - pc.PlayerFeetPosition;
            if (move.sqrMagnitude < 0.01f) return;
            Wire.Send(player, WireKind.Knockback, b.Entity.Identifier, true,
                string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F2}", move.x, move.y, move.z),
                millis: (uint)Mathf.Clamp(Config.KnockbackSeconds * 1000f, 0f, 4095f));
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer knocks {player.UserInfo.Username} back {move.magnitude:F1} m.");
            return;
        }
        var agent = root.GetComponentInChildren<Agent>();
        if (agent == null) return;
        var t = agent.Rigidbody != null ? agent.Rigidbody.transform : agent.transform;
        float distance = meters * Mathf.Clamp(PersonMeters / Size(root), 0.1f, 1f);
        if (distance < 0.1f) return;
        var to = Clear(t, t.position, way, distance, t.gameObject.layer);
        if ((to - t.position).sqrMagnitude < 0.01f) return;
        float now = Time.time;
        if (!Slides.TryGetValue(t, out var s))
        {
            s = new Slide { Root = t, Walker = agent.HasWalker ? agent.Walker : null };
            s.Power = s.Walker != null ? s.Walker.Power : 1f;
            Slides[t] = s;
        }
        s.From = t.position;
        s.To = to;
        s.Start = now;
        s.End = now + Mathf.Max(0.05f, Config.KnockbackSeconds);
        if (s.Walker != null) s.Walker.Power = 0f;
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer knocks {root.SafeName} back {(to - s.From).magnitude:F1} m (size {Size(root):F1} m).");
    }

    public static void Tick()
    {
        if (Slides.Count == 0) return;
        float now = Time.time;
        Done.Clear();
        foreach (var pair in Slides)
        {
            var s = pair.Value;
            if (pair.Key == null)
            {
                Done.Add(pair.Key);
                continue;
            }
            float k = Mathf.Clamp01((now - s.Start) / (s.End - s.Start));
            // Fast at first, easing to a stop.
            s.Root.position = Vector3.Lerp(s.From, s.To, 1f - (1f - k) * (1f - k));
            if (k < 1f) continue;
            if (s.Walker != null) s.Walker.Power = s.Power;
            Done.Add(pair.Key);
        }
        foreach (var t in Done) Slides.Remove(t);
        Done.Clear();
    }

    // Harpoon: moved this far along this way (flat) now, its walker held still. False if it can't go any further.
    public static bool Drag(Transform root, Vector3 way, float meters)
    {
        if (root == null || meters <= 0.01f) return false;
        var to = Clear(root, root.position, way, meters, root.gameObject.layer);
        if ((to - root.position).sqrMagnitude < 0.0001f) return false;
        root.position = to;
        return true;
    }

    // How far it can go that way from here: short of anything solid that isn't moving, and not off a ledge. The point
    // it ends on is on the ground.
    private static Vector3 Clear(Transform self, Vector3 from, Vector3 way, float distance, int layer)
    {
        int mask = Avoidance.SolidFor(layer);
        var up = Vector3.up * 0.6f;
        int n = Physics.SphereCastNonAlloc(from + up, Radius, way, Hits, distance, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider == null || h.collider.attachedRigidbody != null || h.collider.transform.IsChildOf(self)) continue;
            if (h.distance <= 0f) continue;
            distance = Mathf.Min(distance, h.distance - 0.1f);
        }
        // Stepping back from the far end until there's ground no more than a ledge's drop below.
        for (float d = distance; d > 0.1f; d -= 0.5f)
        {
            var end = from + way * d;
            if (Ground(self, end + Vector3.up * 1.5f, mask, out float y) && from.y - y < LedgeMeters) return new Vector3(end.x, y, end.z);
        }
        return from;
    }

    private static bool Ground(Transform self, Vector3 above, int mask, out float y)
    {
        y = 0f;
        int n = Physics.RaycastNonAlloc(above, Vector3.down, Hits, 4f, mask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider == null || h.collider.attachedRigidbody != null || h.collider.transform.IsChildOf(self)) continue;
            if (h.distance < best)
            {
                best = h.distance;
                y = h.point.y;
            }
        }
        return best < float.MaxValue;
    }

    // Its biggest solid extent.
    internal static float Size(NetworkEntity root)
    {
        var bounds = new Bounds(root.transform.position, Vector3.zero);
        bool any = false;
        foreach (var c in root.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger) continue;
            if (!any) bounds = c.bounds;
            else bounds.Encapsulate(c.bounds);
            any = true;
        }
        return any ? Mathf.Max(0.5f, bounds.size.x, bounds.size.y, bounds.size.z) : PersonMeters;
    }
}
