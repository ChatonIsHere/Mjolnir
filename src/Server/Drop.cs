using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// A bound hammer is heavy. Let go, it turns head down as it falls and falls faster; landing head first it thuds and
// stands there, handle up, until it's picked up. Set down on a stunned creature it stands on it and keeps it down
// (creatures only, never players) until it's lifted or the creature dies.
internal static class Drop
{
    // Falling faster than this (m/s) counts as falling; landing at ThudSpeed or more thuds.
    private const float FallSpeed = 0.5f;
    // Within this of straight down, it lands head first and can stand.
    private const float StandDegrees = 50f;
    // How far below the bottom of the head the ground may be for it to stand.
    private const float StandGap = 0.25f;
    // Clear of the ground by more than this, it's in the air and turns head down.
    private const float AirMeters = 0.15f;
    // A pinned creature that has moved this far takes the hammer with it.
    private const float FollowMeters = 0.05f;
    // How near the head a stunned creature must be to be pinned, and how far into its body the head sinks.
    private const float PinReach = 0.6f, PinSink = 0.1f;
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static readonly Collider[] Found = new Collider[32];

    public static int Pinning
    {
        get
        {
            int n = 0;
            foreach (var b in Hammers.All)
                if (b.StandOn != null) n++;
            return n;
        }
    }

    // Each physics step, after Weight and Flight.
    public static void Tick(Bound b)
    {
        var pickup = b.Pickup;
        var body = b.Body;
        bool held = pickup.IsInteractedWith;
        bool released = b.WasHeld && !held;
        b.WasHeld = held;
        if (b.Standing)
        {
            if (b.Flying || held || pickup.IsDocked) Unstand(b);
            else Stand(b);
            return;
        }
        if (body == null || !Config.HeavyDrop || b.Flying || held || pickup.IsDocked || b.Pinned || body.isKinematic)
        {
            b.DropVy = 0f;
            return;
        }
        if (released) b.HeadAxis = Flight.HeadAxis(b);
        var v = body.velocity;
        var head = body.rotation * b.HeadAxis;
        bool headDown = Vector3.Angle(head, Vector3.down) <= StandDegrees;
        // Set down gently, head down, on something it can stand on.
        if (released && v.sqrMagnitude < 1f && headDown && TryStand(b, 0f)) return;
        float was = b.DropVy;
        b.DropVy = v.y;
        // Landed: most of its fall stopped in one step.
        if (was < -FallSpeed * 3f && v.y > was * 0.4f)
        {
            float speed = -was;
            if (speed >= Config.ThudSpeed) Wire.SendToAll(WireKind.Slam, b.Entity.Identifier, true, level: 1);
            if (headDown) TryStand(b, speed);
            return;
        }
        if (v.y > -FallSpeed) return;
        if (!InAir(b)) return;
        // In the air: head down, and heavier than it looks.
        Flight.Face(body, head, Vector3.down, Vector3.zero);
        if (Config.DropGravity > 1f) body.AddForce(Physics.gravity * (Config.DropGravity - 1f), ForceMode.Acceleration);
    }

    // Clear of the world below by more than AirMeters (creatures and loose items don't count: dropped things fall
    // through creatures), or over nothing at all.
    private static bool InAir(Bound b)
    {
        var from = b.Body.worldCenterOfMass;
        float low = Flight.Lowest(b, from.y);
        int n = Physics.RaycastNonAlloc(from, Vector3.down, Hits, from.y - low + AirMeters, Avoidance.SolidFor(b), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (Hits[i].collider != null && Hits[i].collider.attachedRigidbody == null) return false;
        return true;
    }

    // Stands it straight up on its head where it is, if what's under the head will hold it: the ground, or a stunned
    // creature it then pins.
    private static bool TryStand(Bound b, float speed)
    {
        if (!Recipes.Parts(b.Pickup, b.Recipe, out var headPart, out _)) return false;
        var body = b.Body;
        var from = headPart.transform.position;
        int mask = Avoidance.SolidFor(b);
        int n = Physics.RaycastNonAlloc(from + Vector3.up * 0.3f, Vector3.down, Hits, 1.5f, mask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        RaycastHit under = default;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider == null || h.collider.attachedRigidbody == body || h.distance >= best) continue;
            best = h.distance;
            under = h;
        }
        // A stunned creature round the head: dropped items fall through creatures, so it stands on top of it instead.
        var creature = StunnedNear(from, out float top);
        if (creature == null && (best == float.MaxValue || under.collider.attachedRigidbody != null)) return false;
        float surface = creature != null ? top - PinSink : under.point.y;
        // Straight up, turned only as much as it takes, then lowered (or raised) onto what's under it.
        var before = body.rotation;
        body.rotation = Quaternion.FromToRotation(before * b.HeadAxis, Vector3.down) * before;
        body.transform.rotation = body.rotation;
        Physics.SyncTransforms();
        float low = Flight.Lowest(b, body.position.y);
        if (creature == null && low - surface > StandGap + 0.3f)
        {
            body.rotation = before;
            body.transform.rotation = before;
            return false;
        }
        var pos = body.position + Vector3.up * (surface - low + 0.005f);
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        body.position = pos;
        body.transform.position = pos;
        b.Entity.ForcePositionSync();
        b.Standing = true;
        b.StandOn = creature;
        if (creature != null)
        {
            b.StandOffset = creature.transform.InverseTransformPoint(pos);
            b.StandRoot = creature.transform.position;
            var walker = Stun.AgentOf(creature);
            if (walker != null && walker.HasWalker)
            {
                b.StandPower = walker.Walker.Power > 0f ? walker.Walker.Power : 1f;
                walker.Walker.Power = 0f;
            }
            b.NextRestun = Time.time + Config.PinRestunSeconds;
        }
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer stands {(creature != null ? "on " + creature.SafeName + ", pinning it" : "on its head")}"
            + (speed > 0f ? $" (landed at {speed:F1} m/s)." : " (set down)."));
        return true;
    }

    // The nearest stunned creature (never a player) touching a ball round this point, and the top of its body there.
    private static NetworkEntity StunnedNear(Vector3 at, out float top)
    {
        top = 0f;
        int n = Physics.OverlapSphereNonAlloc(at, PinReach, Found, ~0, QueryTriggerInteraction.Collide);
        NetworkEntity best = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            if (c == null || c.attachedRigidbody == null) continue;
            var root = c.GetComponentInParent<NetworkEntity>()?.PrefabRoot;
            if (root == null || root == best || !Stun.Stunned(root) || root.GetComponentInChildren<PlayerController>() != null) continue;
            float d = (c.bounds.ClosestPoint(at) - at).sqrMagnitude;
            if (d >= nearest) continue;
            nearest = d;
            best = root;
        }
        if (best == null) return null;
        // Its body's surface straight down from above the point (its highest solid part if nothing is right under it).
        float under = float.MinValue, any = float.MinValue;
        foreach (var c in best.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger || !c.enabled) continue;
            var bounds = c.bounds;
            any = Mathf.Max(any, bounds.max.y);
            var ray = new Ray(new Vector3(at.x, bounds.max.y + 0.5f, at.z), Vector3.down);
            if (c.Raycast(ray, out var hit, bounds.size.y + 1f)) under = Mathf.Max(under, hit.point.y);
        }
        top = under > float.MinValue ? under : any;
        return top > float.MinValue ? best : null;
    }

    // Standing: still upright, and keeping a pinned creature down.
    private static void Stand(Bound b)
    {
        if (!b.Body.isKinematic) b.Body.isKinematic = true;
        var creature = b.StandOn;
        if (creature == null) return;
        var health = creature.IsBeingDestroyed ? null : creature.GetComponentInChildren<HealthObject>();
        if (health == null || health.Health <= 0f)
        {
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer falls off what it pinned.");
            Unstand(b);
            return;
        }
        var agent = Stun.AgentOf(creature);
        if (agent != null && agent.HasWalker) agent.Walker.Power = 0f;
        if (Time.time >= b.NextRestun)
        {
            b.NextRestun = Time.time + Config.PinRestunSeconds;
            Stun.Hit(creature, Config.PinRestunSeconds + 1f);
        }
        if ((creature.transform.position - b.StandRoot).sqrMagnitude > FollowMeters * FollowMeters)
        {
            b.StandRoot = creature.transform.position;
            var pos = creature.transform.TransformPoint(b.StandOffset);
            b.Body.position = pos;
            b.Body.transform.position = pos;
            b.Entity.ForcePositionSync();
        }
    }

    // Picked up, called, docked, unbound, or what it stood on is gone: ordinary physics again, and a pinned creature
    // walks again.
    public static void Unstand(Bound b)
    {
        if (!b.Standing) return;
        b.Standing = false;
        var creature = b.StandOn;
        b.StandOn = null;
        if (creature != null && !creature.IsBeingDestroyed && Stun.AgentOf(creature) is { HasWalker: true } agent)
            agent.Walker.Power = b.StandPower;
        if (b.Body != null && !b.Flying && !b.Pinned && !b.Pickup.IsDocked) b.Body.isKinematic = false;
        b.DropVy = 0f;
    }
}
