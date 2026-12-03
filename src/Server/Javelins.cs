using System.Collections.Generic;
using Alta.Crafting;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// Mundane spears, thrown by anyone: they fly like an arrow, point first and turning to follow their arc, with a light
// pull toward a creature in a narrow cone ahead. No lock and no return: good aim, not magic. The game's own physics and
// hits do the rest. An attuned spear flies as a bound weapon instead.
internal static class Javelins
{
    private sealed class Throw
    {
        public Pickup Pickup;
        public Rigidbody Body;
        public CraftingPart Head, Handle;
        public float Until, NextLook, Started, Angle;
        public Vector3 From, Expected;
        public bool Hit;
        public NetworkEntity Target, Aimed;
    }

    // How long one flies at most, how slow (m/s) it may get before it counts as landed, the cone (degrees) and reach (m)
    // of the aim help, how hard it pulls (m/s²), how often it looks for a creature, and how fast it turns to point along
    // its path (share of the gap closed per step). A step's velocity further than Bump (m/s) from what gravity and the
    // pull would give means it hit something: it's left to the game from then on.
    private const float MaxSeconds = 6f, Landed = 2f, Cone = 2.5f, Reach = 30f, Pull = 6f, LookEvery = 0.2f, Turn = 0.5f, Bump = 2f;
    private static readonly Dictionary<uint, Throw> Flying = new();
    private static readonly List<uint> Done = new();

    public static int Count => Flying.Count;

    // From the throw postfix: a mundane spear let go of fast enough.
    public static void Thrown(Pickup pickup, HammerRecipe recipe, Player thrower)
    {
        if (pickup.Entity == null || pickup.Rigidbody == null || !Recipes.Parts(pickup, recipe, out var head, out var handle)) return;
        Flying[pickup.Entity.Identifier] = new Throw
        {
            Pickup = pickup, Body = pickup.Rigidbody, Head = head, Handle = handle, Until = Time.time + MaxSeconds,
            Started = Time.time, From = pickup.transform.position, Expected = pickup.Rigidbody.velocity,
        };
        if (Config.Debug) Core.Log.Msg($"{thrower.UserInfo.Username} threw a spear at {pickup.Rigidbody.velocity.magnitude:F1} m/s.");
    }

    // Each physics step.
    public static void Tick(float dt)
    {
        if (Flying.Count == 0) return;
        float now = Time.time;
        Done.Clear();
        foreach (var pair in Flying)
        {
            var t = pair.Value;
            if (t.Body != null && (t.Body.velocity - t.Expected).sqrMagnitude > Bump * Bump) t.Hit = true;
            if (t.Pickup == null || t.Body == null || t.Head == null || t.Handle == null || t.Pickup.IsInteractedWith || t.Pickup.IsDocked
                || now > t.Until || t.Body.velocity.sqrMagnitude < Landed * Landed || t.Hit || Hammers.Of(t.Pickup) != null)
            {
                if (Config.Debug && t.Pickup != null)
                    Core.Log.Msg($"A spear {(t.Hit ? "hit something" : "came down")} {(t.Pickup.transform.position - t.From).magnitude:F1} m away after {now - t.Started:F1} s; "
                        + $"at worst {t.Angle:F0}° off its path once settled{(t.Aimed != null ? $", pulled toward {t.Aimed.SafeName}" : "")}.");
                Done.Add(pair.Key);
                continue;
            }
            var v = t.Body.velocity;
            var axis = Recipes.Middle(t.Head) - Recipes.Middle(t.Handle);
            if (axis.sqrMagnitude > 1e-6f)
            {
                Quaternion.FromToRotation(axis.normalized, v.normalized).ToAngleAxis(out float angle, out var around);
                if (angle > 180f) angle -= 360f;
                if (now - t.Started > 0.3f) t.Angle = Mathf.Max(t.Angle, Mathf.Abs(angle));
                if (!float.IsNaN(around.x)) t.Body.angularVelocity = around * (angle * Mathf.Deg2Rad * Turn / Mathf.Max(dt, 0.005f));
            }
            if (now >= t.NextLook)
            {
                t.NextLook = now + LookEvery;
                t.Target = Targets.Ahead(t.Head.transform.position, v, Reach, Cone);
                if (t.Target != null) t.Aimed = t.Target;
            }
            if (t.Target != null && !t.Target.IsBeingDestroyed)
            {
                var want = (Targets.AimAt(t.Target) - t.Head.transform.position).normalized * v.magnitude;
                t.Body.velocity = v = Vector3.MoveTowards(v, want, Pull * dt);
            }
            t.Expected = v + (t.Body.useGravity ? Physics.gravity * dt : Vector3.zero);
        }
        foreach (var id in Done) Flying.Remove(id);
        Done.Clear();
    }
}
