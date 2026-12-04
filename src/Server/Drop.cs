using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// A bound hammer is heavy, and heaviest at the head. Let go, its weight sits toward the head, it leans head down as it
// falls and falls faster, and lands with a thud, then lies wherever physics leaves it. Let go of from a hand and coming
// down head first on a stunned creature (creatures only, never players), it sticks where its head lands, on that part of
// the body, and keeps it down until it's lifted or the creature dies. A thrown or called hammer falling on one never does.
internal static class Drop
{
    // Falling faster than this (m/s) counts as falling; landing at ThudSpeed or more thuds.
    private const float FallSpeed = 0.5f;
    // Clear of the ground by more than this, it's in the air and leans head down.
    private const float AirMeters = 0.15f;
    // How far toward the head its weight sits while it's loose (0: where the game puts it, 1: the head's middle).
    private const float HeadShare = 0.6f;
    // Leaning head down in the air: turn speed (rad/s) per radian off, at most MaxTurn, eased in at TurnEase (rad/s²).
    private const float TurnGain = 4f, MaxTurn = 7f, TurnEase = 24f;
    // The body part a hammer sticks to, moved this far (m) or turned this much (degrees), takes the hammer with it.
    private const float FollowMeters = 0.03f, FollowDegrees = 3f;
    // How near the head a stunned creature must be to be pinned, and how far into its body the head sinks.
    private const float PinReach = 0.6f, PinSink = 0.1f;
    // It pins only head first (head within this of straight down), once its lowest point is this close to the body.
    private const float PinDegrees = 80f, TouchMeters = 0.08f;
    // A pinned creature's stun is kept this long ahead (s); if it ends anyway, it's stunned again at most this often.
    private const float PinHold = 2f, PinRetry = 1f;
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    // A creature's tall upright blocker (Block Players, to keep players from teleporting into it) isn't its body.
    private static readonly int Blocker = LayerMask.NameToLayer("BlockTeleport");
    private static readonly Collider[] Found = new Collider[32];
    // Falling faster than this (m/s) it's looked at, at most this often (s), in case it has fallen out of the world.
    private const float LostSpeed = 8f, LostLook = 1f;
    private static readonly int Ground = LayerMask.GetMask("Terrain");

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
        if (b.Resting)
        {
            if (b.Flying || held || pickup.IsDocked) Unstand(b);
            else Rest(b);
            return;
        }
        bool loose = body != null && Config.HeavyDrop && !b.Flying && !held && !pickup.IsDocked && !b.Pinned && !body.isKinematic;
        HeadHeavy(b, loose);
        if (!loose)
        {
            b.DropVy = 0f;
            b.Dropped = false;
            return;
        }
        if (released)
        {
            b.HeadAxis = Flight.HeadAxis(b);
            b.Dropped = true;
        }
        var v = body.velocity;
        // Set down gently on a stunned creature.
        if (released && v.sqrMagnitude < 1f && TryPin(b)) return;
        float was = b.DropVy;
        b.DropVy = v.y;
        // Landed: most of its fall stopped in one step.
        if (was < -FallSpeed * 3f && v.y > was * 0.4f)
        {
            b.Dropped = false;
            if (-was >= Config.ThudSpeed) Wire.SendToAll(WireKind.Slam, b.Entity.Identifier, true, level: 1);
            return;
        }
        if (v.y > -FallSpeed)
        {
            // Settled without a fall worth the name: a drop no longer.
            if (b.Dropped && !released && !InAir(b)) b.Dropped = false;
            return;
        }
        if (v.y < -LostSpeed && Time.time >= b.NextLostLook && Lost(b)) return;
        // Coming down onto a stunned creature (it would fall straight through: dropped things do).
        if (TryPin(b)) return;
        if (!InAir(b)) return;
        // In the air: leaning head down, and heavier than it looks.
        Lean(body, body.rotation * b.HeadAxis);
        if (Config.DropGravity > 1f) body.AddForce(Physics.gravity * (Config.DropGravity - 1f), ForceMode.Acceleration);
    }

    // Fallen out of the world (through ground that wasn't there yet, or loaded under it): nothing solid anywhere below,
    // and the ground above it. It's put back on top. In a cave there's a floor below, so it's left alone.
    private static bool Lost(Bound b)
    {
        b.NextLostLook = Time.time + LostLook;
        var body = b.Body;
        var pos = body.position;
        int n = Physics.RaycastNonAlloc(pos, Vector3.down, Hits, 2000f, Avoidance.SolidFor(b), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (Hits[i].collider != null && Hits[i].collider.attachedRigidbody == null) return false;
        if (!Physics.Raycast(pos + Vector3.up * 2000f, Vector3.down, out var top, 2000f, Ground, QueryTriggerInteraction.Ignore)) return false;
        var to = top.point + Vector3.up * 0.5f;
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = to;
        body.transform.position = to;
        b.Entity.ForcePositionSync();
        b.DropVy = 0f;
        b.Dropped = false;
        Core.Log.Msg($"{b.OwnerName}'s hammer fell out of the world at {pos:F1}: put back on the ground at {to:F1}.");
        return true;
    }

    // Its weight toward the head while it's loose; where the game had it otherwise (held, flying, docked, pinned).
    private static void HeadHeavy(Bound b, bool on)
    {
        if (on == b.HeadHeavy || b.Body == null) return;
        b.HeadHeavy = on;
        var body = b.Body;
        body.ResetCenterOfMass();
        if (!on || !Recipes.Parts(b.Pickup, b.Recipe, out var head, out _)) return;
        var heavy = Vector3.Lerp(body.worldCenterOfMass, head.transform.position, HeadShare);
        body.centerOfMass = body.transform.InverseTransformPoint(heavy);
    }

    // Turns the head toward straight down, easing into it, so it still tumbles and swings like something thrown.
    private static void Lean(Rigidbody body, Vector3 head)
    {
        Quaternion.FromToRotation(head, Vector3.down).ToAngleAxis(out float angle, out var axis);
        if (angle > 180f) angle -= 360f;
        if (float.IsNaN(axis.x) || axis.sqrMagnitude < 0.0001f) return;
        var want = axis.normalized * Mathf.Clamp(angle * Mathf.Deg2Rad * TurnGain, -MaxTurn, MaxTurn);
        body.angularVelocity = Vector3.MoveTowards(body.angularVelocity, want, TurnEase * Time.fixedDeltaTime);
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

    // Let go of and coming down head first onto a stunned creature: it stops as it touches, turned as it came, stuck to
    // the part of the body its head landed on.
    private static bool TryPin(Bound b)
    {
        var body = b.Body;
        if (!b.Dropped || Vector3.Angle(body.rotation * b.HeadAxis, Vector3.down) > PinDegrees
            || !Recipes.Parts(b.Pickup, b.Recipe, out var headPart, out _)) return false;
        var creature = StunnedNear(headPart.transform.position, out float top, out var part);
        if (creature == null) return false;
        float low = Flight.Lowest(b, body.position.y);
        // Touching its top, not above it yet, nor already sunk past it (that one missed).
        if (low > top + TouchMeters || low < top - PinReach) return false;
        var pos = body.position + Vector3.up * (top - PinSink - low);
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        HeadHeavy(b, false);
        body.isKinematic = true;
        body.position = pos;
        body.transform.position = pos;
        b.Entity.ForcePositionSync();
        b.Resting = true;
        b.Dropped = false;
        b.StandOn = creature;
        b.StandPart = part != null ? part : creature.transform;
        b.StandOffset = b.StandPart.InverseTransformPoint(pos);
        b.StandTurn = Quaternion.Inverse(b.StandPart.rotation) * body.rotation;
        b.StandRoot = pos;
        var walker = Stun.AgentOf(creature);
        if (walker != null && walker.HasWalker)
        {
            b.StandPower = walker.Walker.Power > 0f ? walker.Walker.Power : 1f;
            walker.Walker.Power = 0f;
        }
        b.NextRestun = 0f;
        Stun.Hold(creature, PinHold);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer sticks to {creature.SafeName}'s {b.StandPart.name}, pinning it "
            + $"(head {Vector3.Angle(body.rotation * b.HeadAxis, Vector3.down):F0}° from straight down).");
        return true;
    }

    // Skewer: a thrown weapon that just hit this creature sticks in it as it is, sunk a little further along its way, on
    // the part of the body nearest its head, and keeps it down as a pin does. False if no part of it is near.
    public static bool Stick(Bound b, NetworkEntity creature)
    {
        if (creature == null || creature.GetComponentInChildren<PlayerController>() != null
            || !Recipes.Parts(b.Pickup, b.Recipe, out var headPart, out _)) return false;
        var at = headPart.transform.position;
        Transform part = null;
        float nearest = PinReach * PinReach * 4f;
        foreach (var c in creature.GetComponentsInChildren<Collider>())
        {
            if (c == null || !Body(c)) continue;
            float d = (c.bounds.ClosestPoint(at) - at).sqrMagnitude;
            if (d >= nearest) continue;
            nearest = d;
            part = c.transform;
        }
        if (part == null) return false;
        var body = b.Body;
        var way = b.LastVelocity.sqrMagnitude > 0.01f ? b.LastVelocity.normalized : Vector3.zero;
        var pos = body.position + way * PinSink;
        Flight.Stop(b);
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        HeadHeavy(b, false);
        body.isKinematic = true;
        body.position = pos;
        body.transform.position = pos;
        b.Entity.ForcePositionSync();
        b.Resting = true;
        b.Dropped = false;
        b.StandOn = creature;
        b.StandPart = part;
        b.StandOffset = part.InverseTransformPoint(pos);
        b.StandTurn = Quaternion.Inverse(part.rotation) * body.rotation;
        b.StandRoot = pos;
        var walker = Stun.AgentOf(creature);
        if (walker != null && walker.HasWalker)
        {
            b.StandPower = walker.Walker.Power > 0f ? walker.Walker.Power : 1f;
            walker.Walker.Power = 0f;
        }
        b.NextRestun = 0f;
        Stun.Hold(creature, PinHold);
        return true;
    }

    // The nearest stunned creature (never a player) touching a ball round this point, the top of its body there, and the
    // part of it nearest the point.
    private static NetworkEntity StunnedNear(Vector3 at, out float top, out Transform part)
    {
        top = 0f;
        part = null;
        int n = Physics.OverlapSphereNonAlloc(at, PinReach, Found, ~0, QueryTriggerInteraction.Collide);
        NetworkEntity best = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            if (c == null || c.attachedRigidbody == null || !Body(c)) continue;
            var root = c.GetComponentInParent<NetworkEntity>()?.PrefabRoot;
            float d = (c.bounds.ClosestPoint(at) - at).sqrMagnitude;
            if (root == null || d >= nearest || (root != best && (!Stun.Stunned(root) || root.GetComponentInChildren<PlayerController>() != null))) continue;
            nearest = d;
            best = root;
            part = c.transform;
        }
        if (best == null) return null;
        // Its body's surface straight down from above the point (its highest solid part if nothing is right under it).
        float under = float.MinValue, any = float.MinValue;
        foreach (var c in best.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger || !Body(c)) continue;
            var bounds = c.bounds;
            any = Mathf.Max(any, bounds.max.y);
            var ray = new Ray(new Vector3(at.x, bounds.max.y + 0.5f, at.z), Vector3.down);
            if (c.Raycast(ray, out var hit, bounds.size.y + 1f)) under = Mathf.Max(under, hit.point.y);
        }
        top = under > float.MinValue ? under : any;
        return top > float.MinValue ? best : null;
    }

    // Part of a creature's body: on, not its blocker, and not a trigger with no size (its hit triggers off).
    private static bool Body(Collider c) => c.enabled && c.gameObject.layer != Blocker && c.bounds.size.sqrMagnitude > 0.0001f;

    // Resting on a creature: keeping it down, and moving with it.
    private static void Rest(Bound b)
    {
        if (!b.Body.isKinematic) b.Body.isKinematic = true;
        var creature = b.StandOn;
        var health = creature == null || creature.IsBeingDestroyed ? null : creature.GetComponentInChildren<HealthObject>();
        if (health == null || health.Health <= 0f)
        {
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer falls off what it pinned.");
            Unstand(b);
            return;
        }
        var agent = Stun.AgentOf(creature);
        if (agent != null && agent.HasWalker) agent.Walker.Power = 0f;
        // Its stun stretched on, never restarted (that would replay the fall); stunned afresh only if it ended anyway.
        if (!Stun.Hold(creature, PinHold) && Time.time >= b.NextRestun)
        {
            b.NextRestun = Time.time + PinRetry;
            Stun.Hit(creature, PinHold);
        }
        // Stuck to the part its head landed on, wherever that part goes.
        var anchor = b.StandPart != null ? b.StandPart : creature.transform;
        var pos = anchor.TransformPoint(b.StandOffset);
        var rot = anchor.rotation * b.StandTurn;
        if ((pos - b.StandRoot).sqrMagnitude > FollowMeters * FollowMeters || Quaternion.Angle(rot, b.Body.rotation) > FollowDegrees)
        {
            b.StandRoot = pos;
            b.Body.position = pos;
            b.Body.rotation = rot;
            b.Body.transform.SetPositionAndRotation(pos, rot);
            b.Entity.ForcePositionSync();
        }
    }

    // Picked up, called, docked, unbound, or what it rested on is gone: ordinary physics again, and a pinned creature
    // gets up when its stun runs out.
    public static void Unstand(Bound b)
    {
        if (!b.Resting) return;
        b.Resting = false;
        var creature = b.StandOn;
        b.StandOn = null;
        b.StandPart = null;
        if (creature != null && !creature.IsBeingDestroyed && Stun.AgentOf(creature) is { HasWalker: true } agent)
            agent.Walker.Power = b.StandPower;
        if (b.Body != null && !b.Flying && !b.Pinned && !b.Pickup.IsDocked) b.Body.isKinematic = false;
        b.DropVy = 0f;
    }
}
