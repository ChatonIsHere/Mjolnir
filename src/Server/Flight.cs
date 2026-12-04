using System;
using UnityEngine;

namespace Runeforged;

// The bound hammer's flight, all on the server. Every physics step a flying hammer's velocity is steered toward
// its goal with a capped acceleration, so it curves smoothly from wherever it's heading, slows when it overshoots and
// comes back. Clients follow the server's body as they do for any item.
internal static class Flight
{
    private const float ScanInterval = 0.1f;
    // Turning to face its way: how fast it closes the angle (per second), and its top spin (rad/s).
    private const float TurnGain = 10f;
    private const float MaxSpin = 25f;
    // Called back, it turns handle first this close to the hand, so the handle meets the grip.
    private const float HandleFirstMeters = 5f;
    // In the last metre it stands upright, head up, handle down, the handle's middle coming to the hand.
    private const float UprightMeters = 1f;
    // Hanging in that last metre longer than this, it's caught as it is.
    private const float UprightCatchSeconds = 0.6f;
    // About how late a sound starts for the players after the server sends it (network and audio buffers).
    private const float SoundLatency = 0.08f;
    // Where a jumping hammer reappears: degrees off the way the caller looks (just outside a headset's view first), and
    // fractions of TeleportRadius, furthest first.
    private static readonly float[] TeleportYaws = { 65f, 80f, 55f, 100f, 125f, 150f, 180f };
    private static readonly float[] TeleportReach = { 1f, 0.75f, 0.5f, 0.3f };

    // A thrown release by its owner. charged is the Power Strike or Power Hit they had charged as they let go.
    public static void Thrown(Bound b, Player thrower, PickupBasedSkill charged, float chargedMultiplier)
    {
        var body = b.Body;
        if (body == null) return;
        var v = body.velocity;
        float speed = v.magnitude;
        // Let go mid-spin by its strap: off along the circle, hard, however slowly the hand itself was going.
        float spun = ThorFlight.Momentum(b);
        if (spun > 0.2f && speed > 1f)
        {
            float fast = Mathf.Lerp(Config.ThrowSpeed, Config.SpinThrowSpeed, spun);
            if (fast > speed)
            {
                v *= fast / speed;
                speed = fast;
                body.velocity = v;
            }
            if (Config.Debug) Core.Log.Msg($"{thrower.UserInfo.Username} let go mid-spin ({spun:P0}): {speed:F1} m/s.");
        }
        if (speed > Config.MaxThrowSpeed)
        {
            v *= Config.MaxThrowSpeed / speed;
            body.velocity = v;
            speed = Config.MaxThrowSpeed;
        }
        if (speed < Config.ThrowSpeed)
        {
            if (Config.Debug && speed >= 2f) Core.Log.Msg($"{thrower.UserInfo.Username} let go of their hammer at {speed:F1} m/s: not a throw.");
            return;
        }
        // It leaves the hand as fast as it was thrown, then flies at its own pace: heavy slower, light faster.
        body.velocity = v * b.Flight.SpeedScale;
        // A tumbler spins in a true plane from the start, picked by how it was thrown: from the hand's own spin
        // (a sidearm throw spins flat, an overarm one head over handle), else from how the handle lay (level and across
        // the throw: flat).
        var spin = body.angularVelocity;
        var over = Vector3.Cross(v, Vector3.up);
        var head = body.rotation * b.HeadAxis;
        if (over.sqrMagnitude < 0.0001f) b.SpinFlat = false;
        else if (spin.sqrMagnitude > 1f) b.SpinFlat = Mathf.Abs(Vector3.Dot(spin.normalized, Vector3.up)) > Mathf.Abs(Vector3.Dot(spin.normalized, over.normalized));
        else b.SpinFlat = Mathf.Abs(head.y) < 0.4f && Mathf.Abs(Vector3.Dot(head, v.normalized)) < 0.6f;
        var plane = b.SpinFlat ? Vector3.up : (over.sqrMagnitude > 0.0001f ? over.normalized : Vector3.right);
        b.SpinAxis = Vector3.Dot(spin, plane) < 0f ? -plane : plane;
        b.Targeted.Clear();
        b.Hits = 0;
        b.Felled = 0;
        b.Turned = 0f;
        b.Chained = false;
        b.Lock = null;
        b.Caller = null;
        b.Distance = 0f;
        b.ChargedSkill = charged;
        b.ChargedMultiplier = chargedMultiplier;
        b.Thrower = thrower;
        b.ThrownAt = Time.time;
        Ranks.Thrown(b);
        Begin(b, Mode.Thrown);
        // Gungnir rank III: thrown anywhere near the way to its mark, it goes for the mark.
        if (Ranks.Marked(b, body.position, body.velocity) is { } mark) Lock(b, mark, Mode.Homing);
        if (Config.Debug) Core.Log.Msg($"{thrower.UserInfo.Username} threw their hammer at {speed:F1} m/s"
            + (charged != null ? $", with {charged.name} charged (x{chargedMultiplier:F2})." : "."));
    }

    // Called back to a hand. Keeps any target list from the throw it's still on. False if it won't come: the caller
    // holds it already, or an admin in Odin mode does (then it sparks).
    public static bool Recall(Bound b, Player caller, Controller hand)
    {
        // A spear stuck in a creature, called by someone with Harpoon: it drags the creature in (or them to it).
        if (Spearcraft.Harpoon(b, caller, hand)) return true;
        // A pick stuck in rock, called by its owner with Grapple: it pulls them up to it first.
        if (Mining.Pull(b, caller, hand)) return true;
        var pickup = b.Pickup;
        if (pickup.IsInteractedWith)
        {
            if (Weight.HeldBy(b, caller.UserInfo.Identifier)) return false;
            if (Odin.AdminHolding(b) is { } admin)
            {
                Odin.Spark(b);
                if (Config.Debug) Core.Log.Msg($"{caller.UserInfo.Username} called {b.OwnerName}'s hammer from {admin.UserInfo.Username}'s hand: it sparks.");
                return false;
            }
            var holder = Weight.Holder(b);
            if (Config.FromHolder == RecallFromHolder.Rip || holder == null)
            {
                pickup.ForceDrop(isForcingClient: true);
            }
            else
            {
                b.Pulled = holder;
                Wire.Send(holder, WireKind.Pull, b.Entity.Identifier, true);
            }
        }
        if (pickup.IsDocked) pickup.Undock(null, isScalingBack: true, 1);
        if (!b.Flying)
        {
            b.Targeted.Clear();
            b.Distance = 0f;
            b.ChargedSkill = null;
            b.ChargedMultiplier = 1f;
        }
        b.Lock = null;
        b.Caller = caller;
        b.CallerHand = hand;
        b.Thrower = caller;
        b.RecallStarted = Time.time;
        b.Teleported = false;
        b.Jumps = 0;
        b.CatchSounded = false;
        b.Catching = false;
        b.Unseen = false;
        b.NextLook = 0f;
        b.TeleportNow = Vector3.Distance(Hand(hand), b.Body.position) > Config.RecallJumpMeters;
        b.StuckFrom = b.Body.position;
        b.StuckSince = Time.time;
        PlanSkyRoute(b, caller);
        Begin(b, Mode.Returning);
        Haul.Start(b);
        if (b.Entity != null)
            Wire.Send(caller, WireKind.Called, b.Entity.Identifier, true, level: hand == caller.PlayerController?.LeftController ? 1u : 2u);
        if (Config.Debug) Core.Log.Msg($"{caller.UserInfo.Username} called {(caller.UserInfo.Identifier == b.Owner ? "their" : b.OwnerName + "'s")} hammer from {Vector3.Distance(Hand(hand), b.Body.position):F0} m.");
        return true;
    }

    // From more than SkyRouteMeters away, with open sky over both the hammer and the caller, and the ground itself (a hill)
    // between them: up over it first, then down. Otherwise it flies straight in, steering round trees and buildings.
    private static readonly int Hill = LayerMask.GetMask("Terrain");

    private static void PlanSkyRoute(Bound b, Player caller)
    {
        b.SkyRoute = false;
        var head = caller.PlayerController?.Head;
        if (b.TeleportNow || head == null) return;
        var pos = b.Body.position;
        float distance = Vector3.Distance(pos, head.position);
        if (distance < Config.SkyRouteMeters || !Sky.Open(pos) || !Sky.Open(head.position)) return;
        if (!Physics.Linecast(pos + Vector3.up * 0.5f, head.position, Hill, QueryTriggerInteraction.Ignore)) return;
        b.SkyRoute = true;
        b.SkyHeight = Mathf.Max(pos.y, head.position.y) + Mathf.Clamp(distance * 0.2f, 15f, 40f);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer takes the sky route over the hill in the way: up to {b.SkyHeight:F0} m, then down.");
    }

    // A flick up: rise to grabbing height where it is and hang there a while, handle down.
    public static void Hover(Bound b, Player owner)
    {
        if (!Free(b)) return;
        b.Lock = null;
        b.Caller = null;
        b.HoverUntil = Time.time + Config.HoverSeconds;
        b.HoverBelow = 0f;
        b.HoverBase = float.NaN;
        b.Distance = 0f;
        Begin(b, Mode.Hover);
        if (Config.Debug) Core.Log.Msg($"{owner.UserInfo.Username} flicked their hammer up: it hovers for {Config.HoverSeconds:F0} s.");
    }

    // A flick any other way: off it goes that way, from the ground or the air, with a wide lock-on cone for a moment.
    // A fresh throw: every creature can be hit again, and it flies its full time.
    public static void Dash(Bound b, Player owner, Vector3 direction)
    {
        if (!Free(b)) return;
        float now = Time.time;
        // From rest (or a hover) it's a new flight; mid-throw, the distance flown so far still counts.
        if (b.Mode is Mode.Idle or Mode.Hover) b.Distance = 0f;
        b.Targeted.Clear();
        b.Hits = 0;
        b.Felled = 0;
        b.Turned = 0f;
        b.Lock = null;
        b.Caller = null;
        b.Thrower = owner;
        b.ThrownAt = now;
        b.DashDirection = direction.normalized;
        // Lying on the ground, it lifts a little as it goes, so it doesn't plough into it.
        if (Ground(b, b.Body.position, 1f, out _) && b.DashDirection.y < 0.3f)
            b.DashDirection = (b.DashDirection + Vector3.up * 0.35f).normalized;
        b.DashUntil = now + 0.3f;
        b.WideConeUntil = now + Config.DashConeSeconds;
        b.NextScan = 0f;
        Begin(b, Mode.Thrown);
        if (Config.Debug) Core.Log.Msg($"{owner.UserInfo.Username} flicked their hammer {Describe(b.DashDirection)}.");
    }

    // Not in anyone's hand; out of any dock.
    private static bool Free(Bound b)
    {
        if (b.Pickup.IsInteractedWith) return false;
        if (b.Pickup.IsDocked) b.Pickup.Undock(null, isScalingBack: true, 1);
        return true;
    }

    private static string Describe(Vector3 d) =>
        Mathf.Abs(d.y) > 0.7f ? (d.y > 0 ? "up" : "down") : $"along ({d.x:F1}, {d.y:F1}, {d.z:F1})";

    public static void CancelRecall(Bound b)
    {
        if (b.Mode != Mode.Returning) return;
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName} let go before the hammer arrived.");
        Stop(b);
    }

    private static void Begin(Bound b, Mode mode)
    {
        bool wasFlying = b.Flying;
        b.Mode = mode;
        b.LastPosition = b.Body.position;
        b.NextScan = 0f;
        b.Body.useGravity = false;
        b.Body.isKinematic = false;
        // Fast and thin: without this it can pass through terrain between physics steps. Speculative works for
        // kinematic bodies too, so it can stay on after the flight.
        b.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        b.Body.maxAngularVelocity = MaxSpin;
        b.HeadAxis = HeadAxis(b);
        b.Body.WakeUp();
        if (!wasFlying) Wire.SendToAll(WireKind.Flight, b.Entity.Identifier, true);
    }

    // Back to ordinary physics. endTrial ends a trial binding with its throw.
    public static void Stop(Bound b, bool endTrial = true)
    {
        if (!b.Flying) return;
        // A call that ends without a catch: the caller's hand stops rumbling.
        if (b.Mode == Mode.Returning && !b.Catching && b.Caller != null && b.Entity != null)
            Wire.Send(b.Caller, WireKind.Called, b.Entity.Identifier, false);
        b.Mode = Mode.Idle;
        Ranks.Flying(b);
        if (b.Body != null) b.Body.useGravity = true;
        if (b.Entity != null) Wire.SendToAll(WireKind.Flight, b.Entity.Identifier, false);
        if (b.Pulled != null && b.Entity != null) Wire.Send(b.Pulled, WireKind.Pull, b.Entity.Identifier, false);
        // A call that ends without a catch: its sound stops.
        if (b.CatchSounded && !b.Catching && b.Entity != null) Wire.Sound(SoundId.Catch, b.Entity.Identifier, false);
        b.CatchSounded = false;
        b.Catching = false;
        b.UprightSince = 0f;
        b.Pulled = null;
        b.Log = null;
        b.Lock = null;
        b.Caller = null;
        b.CallerHand = null;
        b.Targeted.Clear();
        b.Hits = 0;
        b.Felled = 0;
        b.Turned = 0f;
        Unignore(b);
        b.ChargedSkill = null;
        b.ChargedMultiplier = 1f;
        b.Thrower = null;
        if (endTrial && b.Trial && !b.Lent) Hammers.Unbind(b, "its trial throw is over", forget: true);
    }

    public static void Tick(Bound b, float dt)
    {
        if (!b.Flying) return;
        var body = b.Body;
        if (body == null || b.Pickup.IsDocked || (b.Pickup.IsInteractedWith && b.Pulled == null))
        {
            Stop(b);
            return;
        }
        var pos = body.position;
        b.Distance += (pos - b.LastPosition).magnitude;
        b.LastPosition = pos;
        if (body.useGravity) body.useGravity = false;
        var f = b.Flight;
        float now = Time.time;

        // Gungnir never gives up a lock while its target lives.
        if (b.Lock != null && (!b.Lock.Alive || (!b.Gungnir && now - b.LockStarted > Config.LockGiveUpSeconds)))
        {
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer gave up on {b.Lock.Entity?.SafeName}.");
            Drop(b, b.Lock.Id);
            if (!b.Flying) return;
        }

        switch (b.Mode)
        {
            case Mode.Thrown:
                if (now < b.DashUntil) Steer(body, b.DashDirection * (Config.DashSpeed * f.SpeedScale), Config.DashAcceleration, dt);
                else
                {
                    // A pick is thrown to bite into rock: nothing lifts it off the ground.
                    if (!Mining.IsPick(b)) LiftOffGround(b, body, pos, dt);
                    Cruise(b, body, f, dt);
                    if (b.IsAxe && b.SpinFlat && b.ThrowerHas(Skills.Boomerang) && Curve(b, body, dt)) break;
                }
                if (now >= b.NextScan)
                {
                    b.NextScan = now + ScanInterval;
                    var v = body.velocity;
                    if (v.sqrMagnitude > 0.01f && Targets.Find(b, pos, v.normalized, f) is { } t) Lock(b, t, Mode.Homing);
                }
                if (b.Mode == Mode.Thrown && now - b.ThrownAt >= f.FreeFlightSeconds && !Boomerang(b)) Stop(b);
                break;

            case Mode.Homing:
                SteerAround(b, b.Lock.Aim, b.Lock.Entity.PrefabRoot, Mathf.Max(CruiseSpeed(b, body, f, dt), f.MinFlightSpeed),
                    f.SteerAcceleration, dt);
                break;

            case Mode.Returning:
                Return(b, body, pos, f, now, dt);
                if (b.Log != null && b.Mode == Mode.Returning && b.CallerHand != null) Haul.Drag(b, Hand(b.CallerHand), dt);
                break;

            case Mode.Hover:
                if (now >= b.HoverUntil)
                {
                    Stop(b);
                    return;
                }
                // It rides its point: the bob's own speed, plus a pull toward it that eases off as it nears, so it
                // settles instead of overshooting and correcting every step.
                var at = HoverPoint(b, pos, dt, out var drift);
                var want = drift + (at - pos) * HoverPull;
                if (want.sqrMagnitude > 36f) want = want.normalized * 6f;
                Steer(body, want, 25f, dt);
                break;
        }
        Ranks.Flying(b);
        if (!b.Flying) return;
        // A WarHammer hits everything it passes, out and back (not in the last few metres to the hand).
        if (b.Recipe.Head.Kind == HeadKind.Maul && Spinning(b) && now >= b.NextSweep)
        {
            b.NextSweep = now + 0.05f;
            Blast.Sweep(b, body.worldCenterOfMass, SweepMeters);
            if (!b.Flying) return;
        }
        Orient(b);
        b.LastVelocity = body.velocity;
    }

    private const float SweepMeters = 1.6f;
    private const float SpinRate = 16f;
    // Stormbreaker whirls: about five turns a second.
    private const float StormSpin = 32f;

    // Spinning end over end: a WarHammer on its way, until it's close enough to the hand to turn handle first.
    private static bool Spinning(Bound b) =>
        b.Mode is Mode.Thrown or Mode.Homing
        || (b.Mode == Mode.Returning && (b.CallerHand == null || (Hand(b.CallerHand) - b.Body.position).sqrMagnitude > HandleFirstMeters * HandleFirstMeters));

    // Head first on the way, handle first in the last few metres to the hand.
    private static void Orient(Bound b)
    {
        var body = b.Body;
        var v = body.velocity;
        if (b.Mode == Mode.Hover)
        {
            Face(body, body.rotation * b.HeadAxis, Vector3.up, Vector3.up * Config.HoverSpin);
            return;
        }
        if (Upright(b))
        {
            Face(body, body.rotation * b.HeadAxis, Vector3.up, Vector3.zero);
            return;
        }
        if (v.sqrMagnitude < 1f) return;
        // A WarHammer spins end over end on purpose; a rough branch handle tumbles on the way out.
        bool tumble = (b.Recipe.Handle.Kind == HandleKind.Rough || b.Axe != null) && b.Mode is Mode.Thrown or Mode.Homing;
        if ((b.Recipe.Head.Kind == HeadKind.Maul && Spinning(b)) || tumble)
        {
            var axis = Tumble(b, v);
            var head = body.rotation * b.HeadAxis;
            var inPlane = Vector3.ProjectOnPlane(head, axis);
            var align = inPlane.sqrMagnitude > 0.0001f ? Vector3.Cross(head, inPlane.normalized) * AlignGain : Vector3.zero;
            body.angularVelocity = axis * (b.Stormbreaker ? StormSpin : b.Axe != null ? 14f : tumble && b.Recipe.Head.Kind != HeadKind.Maul ? 11f : SpinRate) + align;
            return;
        }
        bool handleFirst = b.Mode == Mode.Returning && b.Lock == null && b.CallerHand != null
            && (Hand(b.CallerHand) - body.position).sqrMagnitude < HandleFirstMeters * HandleFirstMeters;
        var want = handleFirst ? -v.normalized : v.normalized;
        Face(body, body.rotation * b.HeadAxis, want, Vector3.zero);
    }

    // The axis a tumbler spins about: end over end (across its flight, level) or flat (straight up), as it was thrown,
    // following the flight as it curves (SettleDegrees a second).
    private const float SettleDegrees = 360f;
    // How hard the handle is pulled into the spin's plane, so it turns head over handle rather than round a cone.
    private const float AlignGain = 8f;

    private static Vector3 Tumble(Bound b, Vector3 v)
    {
        var over = Vector3.Cross(v, Vector3.up);
        if (over.sqrMagnitude < 0.0001f) return b.SpinAxis;
        var want = b.SpinFlat ? Vector3.up : over.normalized;
        // Called back without being thrown: end over end straight away.
        if (b.SpinAxis.sqrMagnitude < 0.5f) b.SpinAxis = want;
        // Either way round is true; keep the way it's already spinning.
        if (Vector3.Dot(want, b.SpinAxis) < 0f) want = -want;
        b.SpinAxis = Vector3.RotateTowards(b.SpinAxis, want, SettleDegrees * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f).normalized;
        return b.SpinAxis;
    }

    // Called back, in the last metre to the hand (by the handle).
    private static bool Upright(Bound b) =>
        b.Mode == Mode.Returning && b.Lock == null && b.CallerHand != null
        && (GripPoint(b) - Hand(b.CallerHand)).sqrMagnitude < UprightMeters * UprightMeters;

    // Where a hand takes it: the middle of the handle (the middle of the hammer if the handle can't be found).
    private static Vector3 GripPoint(Bound b) => b.Grip != null ? b.Grip.bounds.center : b.Body.worldCenterOfMass;

    // The handle's biggest solid collider of its own.
    public static Collider FindGrip(Bound b) => Recipes.Parts(b.Pickup, b.Recipe, out _, out var handle) ? Recipes.Grip(handle) : null;

    // Turns the head axis toward the wanted way, plus any extra spin.
    internal static void Face(Rigidbody body, Vector3 axis, Vector3 want, Vector3 extra)
    {
        Quaternion.FromToRotation(axis, want).ToAngleAxis(out float angle, out var turn);
        if (angle > 180f) angle -= 360f;
        if (float.IsNaN(turn.x) || turn.sqrMagnitude < 0.0001f)
        {
            body.angularVelocity = extra;
            return;
        }
        float spin = Mathf.Clamp(angle * Mathf.Deg2Rad * TurnGain, -MaxSpin, MaxSpin);
        body.angularVelocity = turn.normalized * spin + extra;
    }

    // Grabbing height above the ground under the hammer, or where it is if there's no ground below.
    // Bobbing gently up and down while it hovers.
    private const float BobMeters = 0.06f, BobSeconds = 2.4f;

    // A thrown hammer leaves at the speed it was thrown and picks up speed to its cruise (heavier slower), never slowing
    // to it if it was thrown faster.
    private static float CruiseSpeed(Bound b, Rigidbody body, FlightProfile f, float dt)
    {
        float speed = body.velocity.magnitude, cruise = Config.ThrowCruiseSpeed * f.SpeedScale;
        return speed >= cruise ? speed : Mathf.MoveTowards(speed, cruise, Config.ThrowAcceleration * dt);
    }

    private static void Cruise(Bound b, Rigidbody body, FlightProfile f, float dt)
    {
        float speed = body.velocity.magnitude;
        if (speed < 0.5f) return;
        float want = CruiseSpeed(b, body, f, dt);
        if (want > speed) body.velocity *= want / speed;
    }

    // At least HoverClearance between the bottom of the handle and the ground, however long the handle.
    private const float HoverClearance = 0.5f;

    private const float HoverPull = 4f;

    // Its height is settled once: how far it hangs below its middle only grows (as it stands up, not as it wobbles),
    // and the height eases toward where that puts it. drift: how fast the bob itself moves it now.
    private static Vector3 HoverPoint(Bound b, Vector3 pos, float dt, out Vector3 drift)
    {
        float since = Time.time - (b.HoverUntil - Config.HoverSeconds), w = 2f * Mathf.PI / BobSeconds;
        drift = Vector3.up * (BobMeters * w * Mathf.Cos(since * w));
        if (Ground(b, pos, 40f, out float y))
        {
            b.HoverBelow = Mathf.Max(b.HoverBelow, pos.y - Lowest(b, pos.y));
            float goal = y + Mathf.Max(Config.HoverHeight, b.HoverBelow + HoverClearance);
            b.HoverBase = float.IsNaN(b.HoverBase) ? goal : Mathf.MoveTowards(b.HoverBase, goal, 2f * dt);
        }
        else if (float.IsNaN(b.HoverBase)) b.HoverBase = pos.y;
        return new Vector3(pos.x, b.HoverBase + BobMeters * Mathf.Sin(since * w), pos.z);
    }

    // How high its lowest point is above the ground below (NaN with no ground found).
    public static float Clearance(Bound b) =>
        Ground(b, b.Body.worldCenterOfMass, 40f, out float y) ? Lowest(b, b.Body.position.y) - y : float.NaN;

    // The bottom of its lowest solid collider (a long handle is often several boxes, so not just the biggest one).
    internal static float Lowest(Bound b, float otherwise)
    {
        if (b.Solids == null)
        {
            var all = b.Pickup.GetComponentsInChildren<Collider>();
            int n = 0;
            foreach (var c in all)
                if (c != null && !c.isTrigger) all[n++] = c;
            System.Array.Resize(ref all, n);
            b.Solids = all;
        }
        float low = float.MaxValue;
        foreach (var c in b.Solids)
            if (c != null && c.enabled && c.bounds.min.y < low) low = c.bounds.min.y;
        return low < float.MaxValue ? low : otherwise;
    }

    // Thrown low or downward by mistake, it levels out above the ground instead of diving into it, keeping its speed:
    // the lower its lowest point, the slower it may fall, to nothing LiftFloor above the ground (below that it rises a
    // little). Not while it chases a target or dashes, which go where they're sent.
    private const float LiftFloor = 0.5f, LiftEasing = 25f, LiftMost = 150f;

    private static void LiftOffGround(Bound b, Rigidbody body, Vector3 pos, float dt)
    {
        float meters = Config.GroundLiftMeters;
        var v = body.velocity;
        // The ground below, or a quarter of a second ahead if that's higher (rising ground).
        var ahead = pos + new Vector3(v.x, 0f, v.z) * 0.25f;
        bool below = Ground(b, pos, meters, out float y);
        if (Ground(b, ahead, meters, out float yAhead) && (!below || yAhead > y)) y = yAhead;
        else if (!below) return;
        float h = Lowest(b, pos.y) - y;
        float allowed = h > LiftFloor ? -Mathf.Sqrt(2f * LiftEasing * (h - LiftFloor)) : Mathf.Min(1.5f, (LiftFloor - h) * 3f);
        if (v.y >= allowed) return;
        float speed = v.magnitude;
        v.y = Mathf.MoveTowards(v.y, allowed, LiftMost * dt);
        var flat = new Vector3(v.x, 0f, v.z);
        float across = speed * speed - v.y * v.y;
        if (flat.sqrMagnitude > 0.0001f && across > 0f) flat *= Mathf.Sqrt(across) / flat.magnitude;
        body.velocity = new Vector3(flat.x, v.y, flat.z);
    }

    private static readonly RaycastHit[] Hits = new RaycastHit[16];

    // The height of the ground below, skipping the hammer's own colliders.
    internal static bool Ground(Bound b, Vector3 pos, float depth, out float y)
    {
        y = 0f;
        int n = Physics.RaycastNonAlloc(pos + Vector3.up, Vector3.down, Hits, depth + 1f, Avoidance.SolidFor(b), QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            if (Hits[i].rigidbody != null && Hits[i].rigidbody == b.Body) continue;
            if (Hits[i].distance < best)
            {
                best = Hits[i].distance;
                y = Hits[i].point.y;
            }
        }
        return best < float.MaxValue;
    }

    internal static Vector3 HeadAxis(Bound b)
    {
        if (!Recipes.Parts(b.Pickup, b.Recipe, out var head, out var handle)) return b.HeadAxis;
        // Along the handle, pointing from the middle of the handle to the middle of the head. (Not from the centre of
        // mass: on a heavy head with an axe blade beside it, that's nearly at the head, and the sign could flip.)
        var along = handle.LengthAxis;
        var grip = b.Grip != null ? b.Grip : FindGrip(b);
        var from = grip != null ? grip.bounds.center : handle.transform.position;
        if (Vector3.Dot(Middle(head.transform) - from, along) < 0f) along = -along;
        var local = b.Body.transform.InverseTransformDirection(along);
        return local.sqrMagnitude > 0.0001f ? local.normalized : b.HeadAxis;
    }

    // The middle of a part's solid colliders (its transform if it has none).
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

    private static void Return(Bound b, Rigidbody body, Vector3 pos, FlightProfile f, float now, float dt)
    {
        var caller = b.Caller;
        var pc = caller?.PlayerController;
        if (pc == null || !pc.IsAlive || !Runeforged.Recall.Playing(caller) || b.CallerHand == null)
        {
            Stop(b);
            return;
        }
        var hand = Hand(b.CallerHand);
        var toHand = hand - pos;
        float distance = toHand.magnitude;

        if (b.CallerHand.Interactor.IsInteracting)
        {
            // Their hand took something else on the way.
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hand took something else; the hammer stops.");
            Stop(b);
            return;
        }
        // Caught when the handle's middle reaches the hand (it comes in upright for that), or when it has hung in
        // the last metre too long.
        var grip = GripPoint(b);
        float gripGap = (grip - hand).magnitude;
        // A little slack before the clock restarts: a long handle hovers right about a metre off.
        if (gripGap > UprightMeters + 0.5f || b.Lock != null) b.UprightSince = 0f;
        else if (b.UprightSince == 0f)
        {
            b.UprightSince = now;
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer is within a metre of the hand ({distance:F2} m from its middle), turning upright.");
        }
        if (gripGap <= Config.CatchRadius || (b.UprightSince > 0f && now - b.UprightSince > UprightCatchSeconds && gripGap <= UprightMeters))
        {
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer caught by {(gripGap <= Config.CatchRadius ? "the handle" : "waiting")}: handle {gripGap:F2} m from the hand"
                + $"{(b.UprightSince > 0f ? $", {now - b.UprightSince:F2} s upright" : "")}.");
            if (gripGap <= Config.CatchRadius) PerfectCatch(b, now);
            Catch(b);
            return;
        }
        // A metre's progress resets the stuck clock. Stuck too long, it jumps (again, if it gets stuck after a jump),
        // or right by the hand, it's simply caught; out too long altogether, it jumps once.
        if ((pos - b.StuckFrom).sqrMagnitude > 1f)
        {
            b.StuckFrom = pos;
            b.StuckSince = now;
        }
        bool stuck = now - b.StuckSince > Config.TeleportAfterSeconds;
        if (stuck && distance < 3f)
        {
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer was stuck {distance:F1} m from the hand: caught.");
            Catch(b);
            return;
        }
        if (b.TeleportNow || stuck || (!b.Teleported && now - b.RecallStarted > Config.RecallHardSeconds))
        {
            if (stuck && Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer was stuck at {pos:F1}, touching {Touching(b, pos)}.");
            b.TeleportNow = false;
            b.SkyRoute = false;
            Teleport(b, pc, hand);
            b.StuckFrom = b.Body.position;
            b.StuckSince = now;
            return;
        }
        // Winds up over the first moment of the recall (braking first if it was flying away).
        float ramp = Config.RecallRampSeconds <= 0f ? 1f : Mathf.Clamp01((now - b.RecallStarted) / Config.RecallRampSeconds);
        ramp = Mathf.Max(0.1f, ramp * ramp * (3f - 2f * ramp));
        float boost = Boost(b, pc, pos, distance, now);
        if (b.SkyRoute)
        {
            if (pos.y < b.SkyHeight)
            {
                // Climbing, leaning a little toward the caller.
                var flat = toHand;
                flat.y = 0f;
                var up = (Vector3.up + (flat.sqrMagnitude > 0.01f ? flat.normalized * 0.35f : Vector3.zero)).normalized;
                SteerAround(b, pos + up * 10f, null, f.ReturnSpeed * 1.5f * boost * ramp, f.SteerAcceleration * 1.5f * boost, dt);
                return;
            }
            b.SkyRoute = false;
        }
        if (b.Lock != null)
        {
            SteerAround(b, b.Lock.Aim, b.Lock.Entity.PrefabRoot, Mathf.Max(body.velocity.magnitude, f.MinFlightSpeed),
                f.SteerAcceleration, dt);
            return;
        }
        if (now >= b.NextScan && distance > 2f)
        {
            b.NextScan = now + ScanInterval;
            // Something in the way home gets hit too, if it's nearer than the hand.
            if (Targets.Find(b, pos, toHand / distance, f) is { } t && (t.Aim - pos).sqrMagnitude < distance * distance)
            {
                Lock(b, t, Mode.Returning);
                return;
            }
        }
        // Faster over a long way, and no faster than it can still stop at the hand.
        float top = (distance > 30f ? f.ReturnSpeed * 1.5f : f.ReturnSpeed) * boost;
        // The catch sound, started so its catch lands on the real one (from partway in if it's nearly there).
        if (!b.CatchSounded && !b.TeleportNow)
        {
            // From the handle's middle, as the catch is; and the sound reaches the players a little late.
            float gap = gripGap;
            float eta = TimeToHand(b, f, gap, Vector3.Dot(body.velocity, toHand / Mathf.Max(0.01f, distance)), now, boost) - SoundLatency;
            if (eta <= Config.CatchLeadSeconds)
            {
                b.CatchSounded = true;
                b.CatchDueAt = now + Mathf.Max(0f, eta) + SoundLatency;
                Wire.Sound(SoundId.Catch, b.Entity.Identifier, true, Mathf.Max(0f, Config.CatchLeadSeconds - eta));
                if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer is {eta:F2} s from the hand ({distance:F1} m): catch sound from {Config.CatchLeadSeconds - eta:F2} s in.");
            }
        }
        float speed = Mathf.Min(top * ramp, Mathf.Sqrt(2f * f.SteerAcceleration * distance) + 1f);
        // Close in, it aims to put the handle's middle in the hand, not its own middle.
        var goal = distance < HandleFirstMeters ? hand + (pos - grip) : hand;
        SteerAround(b, goal, pc.Entity.PrefabRoot, Mathf.Min(speed, Mathf.Sqrt(2f * f.SteerAcceleration * gripGap) + 1f),
            f.SteerAcceleration * 1.5f * boost, dt);
    }

    // Out of the caller's sight it comes UnseenReturnSpeed times faster and harder, until it's in view or within the last
    // UnseenNearMeters, where it's back to its own speed for the catch they watch.
    private const float UnseenNearMeters = 12f, LookSeconds = 0.1f;

    private static float Boost(Bound b, PlayerController pc, Vector3 pos, float distance, float now)
    {
        if (Config.UnseenSpeed <= 1f || distance <= UnseenNearMeters || pc?.Head == null) return 1f;
        if (now >= b.NextLook)
        {
            b.NextLook = now + LookSeconds;
            var head = pc.Head;
            bool was = b.Unseen;
            b.Unseen = Vector3.Angle(head.forward, pos - head.position) > Config.UnseenDegrees || !Targets.Clear(head.position, pos, b.Entity);
            if (Config.Debug && b.Unseen != was) Core.Log.Msg($"{b.OwnerName}'s hammer is {(b.Unseen ? "out of" : "in")} sight {distance:F0} m off.");
        }
        return b.Unseen ? Config.UnseenSpeed : 1f;
    }

    private static readonly Collider[] Near = new Collider[16];

    // For the log: what's within half a metre of a stuck hammer, besides itself.
    private static string Touching(Bound b, Vector3 pos)
    {
        int n = Physics.OverlapSphereNonAlloc(pos, 0.5f, Near, ~0, QueryTriggerInteraction.Ignore);
        var s = new System.Text.StringBuilder();
        for (int i = 0; i < n; i++)
        {
            var c = Near[i];
            Near[i] = null;
            if (c == null || (c.attachedRigidbody != null && c.attachedRigidbody == b.Body)) continue;
            var root = c.GetComponentInParent<Alta.Networking.NetworkEntity>()?.PrefabRoot;
            s.Append(c.name).Append(" (").Append(LayerMask.LayerToName(c.gameObject.layer)).Append(", ")
                .Append(root != null ? root.SafeName : "no entity").Append(") ");
        }
        return s.Length > 0 ? s.ToString().Trim() : "nothing";
    }

    // How long until the catch, flying straight in by Return's own rules: from its speed toward the hand now, winding
    // up over the recall's first moment, faster beyond 30 m, slowing to stop at the hand, its speed changing no faster
    // than it can steer. Stops counting past the lead it's asked about.
    private static float TimeToHand(Bound b, FlightProfile f, float distance, float speed, float now, float boost)
    {
        const float Dt = 0.02f;
        float left = distance - Config.CatchRadius, t = 0f;
        while (left > 0f && t < Config.CatchLeadSeconds + 0.5f)
        {
            float since = now + t - b.RecallStarted;
            float ramp = Config.RecallRampSeconds <= 0f ? 1f : Mathf.Clamp01(since / Config.RecallRampSeconds);
            ramp = Mathf.Max(0.1f, ramp * ramp * (3f - 2f * ramp));
            // Out of sight, faster until the last stretch (as if it stays out of sight).
            float near = left > UnseenNearMeters ? boost : 1f;
            float top = (left > 30f ? f.ReturnSpeed * 1.5f : f.ReturnSpeed) * near, accel = f.SteerAcceleration * 1.5f * near;
            float want = Mathf.Min(top * ramp, Mathf.Sqrt(2f * f.SteerAcceleration * left) + 1f);
            speed = Mathf.MoveTowards(speed, want, accel * Dt);
            left -= Mathf.Max(0.1f, speed) * Dt;
            t += Dt;
        }
        return t;
    }

    private static void Lock(Bound b, Target t, Mode mode)
    {
        b.Lock = t;
        b.LockStarted = Time.time;
        b.Mode = mode;
        RuneMarks.Flare(b.Pickup, Futhark.Tiwaz);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer locked onto {t.Entity.SafeName} at {Vector3.Distance(t.Aim, b.Body.position):F1} m.");
    }

    // A target is done with, hit or given up on: never again this throw.
    private static void Drop(Bound b, uint target)
    {
        b.Targeted.Add(target);
        b.Lock = null;
        if (b.Mode == Mode.Homing) Stop(b);
    }

    // Ricochets and pierces get weaker with each creature already hit this throw.
    public static float ChainMultiplier(Bound b) => b.Hits == 0 ? 1f : b.Recipe.Head.Kind switch
    {
        HeadKind.Nimble => Mathf.Pow(0.85f, b.Hits),
        HeadKind.Breaker => Mathf.Pow(0.8f, b.Hits),
        _ => 1f,
    };

    // A living thing was hit (directly, or by a WarHammer's sweep). On the way out, what happens next is the head's:
    // a small one ricochets to the next target, a standard one springs back to the thrower, a metal one goes through,
    // a WarHammer spins on through. Called back, it carries on to the hand.
    public static void Struck(Bound b, Alta.Networking.NetworkEntity target)
    {
        b.Targeted.Add(target.Identifier);
        if (b.Lock != null && b.Lock.Id == target.Identifier) b.Lock = null;
        b.Hits++;
        if (b.Mode is not (Mode.Thrown or Mode.Homing)) return;
        // An axe cleaves through what it hits (an enchanted one up to two, Stormbreaker up to four), then comes back on
        // its own.
        if (b.Axe != null)
        {
            if (b.Hits < (b.Def == Weapons.Stormbreaker ? 4 : 2)) PassThrough(b, target);
            else if (!Rebound(b)) Stop(b);
            return;
        }
        switch (b.Recipe.Head.Kind)
        {
            // Gungnir from rank II pierces on through to the next creature in line (up to three); a spear that can't
            // go on skewers a creature that's down (Skewer).
            case HeadKind.Spear when b.Gungnir && b.Rank >= 2 && b.Hits <= 3 && InLine(b):
                PassThrough(b, target);
                return;
            case HeadKind.Spear when Spearcraft.Skewer(b, target):
                return;
            case HeadKind.Nimble when b.Hits <= 2 && Ricochet(b):
                return;
            case HeadKind.Breaker when b.Hits <= 2:
            case HeadKind.Maul:
                PassThrough(b, target);
                return;
            case HeadKind.Smith when Rebound(b):
                return;
        }
        if (!Boomerang(b)) Stop(b);
    }

    // Boomerang: a sidearm-thrown (spinning flat) axe curves round, the way its spin carries it, and once it has come
    // round to face back it flies home to the thrower. True once it's on its way home.
    private static bool Curve(Bound b, Rigidbody body, float dt)
    {
        var v = body.velocity;
        float speed = v.magnitude;
        var side = Vector3.Cross(b.SpinAxis, v);
        if (speed < 1f || side.sqrMagnitude < 0.0001f || Config.CurveRadius <= 0f) return false;
        float turn = speed / Config.CurveRadius * dt;
        body.velocity = (v + side.normalized * (speed * turn)).normalized * speed;
        b.Turned += turn;
        if (b.Turned < CurveHome) return false;
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s axe curved round {b.Turned * Mathf.Rad2Deg:F0}°.");
        Practice.Did(b.Owner, Skills.Boomerang);
        return Rebound(b);
    }

    // How far round (radians) a curving throw comes before it heads home.
    private const float CurveHome = 3.3f;

    // A Tonfa handle comes back to the thrower on its own when its flight out is over.
    // Gungnir always does: to the thrower's hand, or hovering where it is for a call if their hands are full.
    private static bool Boomerang(Bound b)
    {
        if (!(b.Recipe.Handle.Boomerang || b.Axe != null || b.Gungnir)) return false;
        if (Rebound(b)) return true;
        if (!b.Gungnir || b.Thrower == null) return false;
        Hover(b, b.Thrower);
        return b.Mode == Mode.Hover;
    }

    // Another creature ahead in the way it was going, within its homing range.
    private static bool InLine(Bound b)
    {
        var v = b.LastVelocity;
        return v.sqrMagnitude > 0.01f && Targets.Find(b, b.Body.position, v.normalized, b.Flight) != null;
    }

    // Off to the nearest other target within 8 m, any direction.
    private static bool Ricochet(Bound b)
    {
        var pos = b.Body.position;
        var t = Targets.Find(b, pos, b.LastVelocity.sqrMagnitude > 0.01f ? b.LastVelocity.normalized : Vector3.up, b.Flight, 8f, 180f);
        if (t == null) return false;
        float speed = Mathf.Max(b.LastVelocity.magnitude, b.Flight.MinFlightSpeed);
        b.Body.velocity = (t.Aim - pos).normalized * speed;
        Lock(b, t, Mode.Homing);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer ricocheted to {t.Entity.SafeName} ({b.Hits} hit so far).");
        return true;
    }

    // Through it and on: the same way, no longer colliding with it, free to find the next.
    private static void PassThrough(Bound b, Alta.Networking.NetworkEntity target)
    {
        var mine = b.Pickup.GetComponentsInChildren<Collider>();
        foreach (var theirs in target.GetComponentsInChildren<Collider>())
        {
            if (theirs == null || theirs.isTrigger) continue;
            foreach (var c in mine)
            {
                if (c == null || c.isTrigger) continue;
                Physics.IgnoreCollision(c, theirs, true);
                b.Ignored.Add((c, theirs));
            }
        }
        if (b.LastVelocity.sqrMagnitude > 0.01f) b.Body.velocity = b.LastVelocity;
        b.Lock = null;
        b.Mode = Mode.Thrown;
        b.NextScan = 0f;
    }

    private static void Unignore(Bound b)
    {
        foreach (var (a, c) in b.Ignored)
            if (a != null && c != null) Physics.IgnoreCollision(a, c, false);
        b.Ignored.Clear();
    }

    // Back to the thrower's empty hand, if they have one and are up and about.
    private static bool Rebound(Bound b)
    {
        var thrower = b.Thrower;
        var pc = thrower?.PlayerController;
        if (pc == null || !pc.IsAlive || !Runeforged.Recall.Playing(thrower)) return false;
        Controller hand = !pc.RightController.Interactor.IsInteracting ? pc.RightController
            : !pc.LeftController.Interactor.IsInteracting ? pc.LeftController : null;
        if (hand == null) return false;
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer springs back to {thrower.UserInfo.Username}.");
        return Recall(b, thrower, hand);
    }

    // Hitting the world on an unlocked throw ends the flight. Locked on, or on the way back, it keeps going: the
    // give-up timer and the teleport get it unstuck.
    public static void Collided(Bound b, Collision collision) => Core.Guard("hammer collision", () =>
    {
        // A thrown axe fells or splits trees (Feller, Splitter).
        if (Clearcut.Try(b, collision)) return;
        // Locked on, it keeps steering past whatever it grazes; the give-up timer ends a lock that can't get there.
        if (b.Mode != Mode.Thrown || Time.time < b.DashUntil + 0.2f) return;
        var detector = collision.collider != null ? collision.collider.GetComponentInParent<Alta.Impact.ImpactDetector>() : null;
        // A pick bites into a boulder, or with Grapple sticks in rock or earth.
        if (Mining.IsPick(b) && (Mining.Bite(b, collision, detector) || Mining.Stick(b, collision))) return;
        if (detector != null && detector.HasHealth) return;
        // An axe never blasts: its charge is for its chain lightning (and Stormbreaker's Bifrost).
        if (b.Overcharged && !b.IsAxe)
        {
            var at = collision.contactCount > 0 ? collision.GetContact(0).point : b.Body.position;
            Blast.Explode(b, at, null);
        }
        if (Config.Debug)
        {
            var c = collision.collider;
            var root = c != null ? c.GetComponentInParent<Alta.Networking.NetworkEntity>()?.PrefabRoot : null;
            Core.Log.Msg($"{b.OwnerName}'s hammer hit {c?.name} (layer {(c != null ? LayerMask.LayerToName(c.gameObject.layer) : "")}, "
                + $"of {root?.SafeName ?? "nothing"}, detector {(detector != null ? detector.name : "none")}) after {b.Distance:F1} m.");
            if (root != null && b.Lock != null && root == b.Lock.Entity.PrefabRoot)
                foreach (var d in root.GetComponentsInChildren<Alta.Impact.ImpactDetector>())
                    Core.Log.Msg($"  detector {d.name} health {d.HasHealth}, colliders: "
                        + string.Join(", ", System.Linq.Enumerable.Select(d.GetComponentsInChildren<Collider>(),
                            x => $"{x.name} ({LayerMask.LayerToName(x.gameObject.layer)}{(x.isTrigger ? ", trigger" : "")})")));
        }
        // A Tonfa (or an axe) that hits a wall comes back.
        if (Boomerang(b)) return;
        Stop(b);
    });

    // Toward the goal, around whatever is in the way, slower while it has to turn.
    private static void SteerAround(Bound b, Vector3 goal, Alta.Networking.NetworkEntity goalRoot, float speed,
        float acceleration, float dt)
    {
        var body = b.Body;
        var direction = Avoidance.Direction(b, body.position, goal, goalRoot, out float clearance);
        Steer(body, direction * (speed * Mathf.Lerp(0.4f, 1f, clearance)), acceleration, dt);
    }

    private static void Steer(Rigidbody body, Vector3 desired, float acceleration, float dt)
    {
        var v = body.velocity;
        var dv = desired - v;
        float max = acceleration * dt;
        if (dv.sqrMagnitude > max * max) dv *= max / dv.magnitude;
        body.velocity = v + dv;
    }

    // Caught by the handle on the beat of the catch sound: a thump in the hand and, with Thor, a little charge back.
    private static void PerfectCatch(Bound b, float now)
    {
        var caller = b.Caller;
        if (!b.CatchSounded || caller?.UserInfo == null || caller.UserInfo.Identifier != b.Owner || b.Entity == null) return;
        float off = now - b.CatchDueAt;
        if (Mathf.Abs(off) > Config.PerfectCatchSeconds) return;
        bool thor = Skills.Has(caller, Skills.Charger(b.Def)) || Odin.IsOn(caller);
        if (thor && Config.PerfectCatchCharge > 0f)
        {
            b.Overcharge = Mathf.Min(1f, b.Overcharge + Config.PerfectCatchCharge);
            b.OverchargedUntil = now + Config.OverchargeSeconds;
            Stormcall.SendCharge(b);
        }
        Wire.Send(caller, WireKind.Called, b.Entity.Identifier, true, level: PerfectLevel);
        Core.Log.Msg($"{b.OwnerName} caught their hammer on the beat ({off * 1000f:+0;-0} ms){(thor ? $": charge {b.Overcharge:P0}" : "")}.");
    }

    // Wire Called with this level: a perfect catch (1 and 2 are the calling hand, left and right).
    public const uint PerfectLevel = 3;

    private static void Catch(Bound b)
    {
        var hand = b.CallerHand;
        b.Catching = true;
        var name = b.Caller?.UserInfo?.Username ?? b.OwnerName;
        Odin.Used(b.Caller, b);
        Stop(b);
        try
        {
            hand.Interactor.StartInteract(b.Pickup, isFromNetwork: false, isForced: true, isForcingHold: false);
        }
        catch (Exception e)
        {
            Core.Log.Warning($"Couldn't put the hammer in {name}'s hand: {e.Message}");
        }
        if (Config.Debug) Core.Log.Msg($"{name} caught {(name == b.OwnerName ? "their" : b.OwnerName + "'s")} hammer.");
    }

    // Too long on the way, or too far to fly in time: it reappears as far off as it can (up to TeleportRadius), where
    // the caller can see it but just outside where they're looking, on the side it really is, already flying in. It
    // looks as if it came all the way.
    private static void Teleport(Bound b, PlayerController pc, Vector3 hand)
    {
        b.Teleported = true;
        b.Log = null;
        int first = Mathf.Min(b.Jumps++, TeleportReach.Length - 1);
        int solid = Avoidance.SolidFor(b);
        var head = pc.Head.position;
        var forward = pc.Head.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        forward.Normalize();
        var toHammer = b.Body.position - head;
        float side = Vector3.Dot(toHammer, Vector3.Cross(Vector3.up, forward)) >= 0f ? 1f : -1f;
        float far = Mathf.Max(8f, Config.TeleportRadius);
        for (int r = first; r < TeleportReach.Length; r++)
        {
            float distance = Mathf.Max(6f, far * TeleportReach[r]);
            foreach (float yaw in TeleportYaws)
                for (int k = 0; k < 2; k++)
                {
                    float sign = k == 0 ? side : -side;
                    var point = head + Quaternion.Euler(0f, yaw * sign, 0f) * forward * distance + Vector3.up * (1.5f + distance * 0.1f);
                    if (Physics.CheckSphere(point, 0.4f, solid, QueryTriggerInteraction.Ignore)) continue;
                    // In the caller's sight, and a clear flight to their hand.
                    if (!Sees(point, head, solid) || !Sees(point, hand, solid)) continue;
                    MoveTo(b, point, (hand - point).normalized * b.Flight.ReturnSpeed);
                    if (b.Pulled?.PlayerController != null)
                        b.Pulled.PlayerController.ForceTeleportTo(Physics.Raycast(point, Vector3.down, out var ground, 50f, solid, QueryTriggerInteraction.Ignore)
                            ? ground.point : point - Vector3.up * 1.2f);
                    if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s hammer jumped to {Vector3.Distance(point, head):F1} m from its caller, {yaw:F0} degrees off their view.");
                    return;
                }
        }
        if (Config.Debug) Core.Log.Msg($"No clear spot near {b.OwnerName}'s caller; the hammer keeps flying.");
    }

    private static readonly RaycastHit[] SightHits = new RaycastHit[16];

    // Nothing the hammer would hit between the two points; players and items don't count (the caller's own body is
    // at one end).
    public static bool Sees(Vector3 from, Vector3 to, int mask)
    {
        var way = to - from;
        float length = way.magnitude;
        if (length < 0.01f) return true;
        int n = Physics.RaycastNonAlloc(from, way / length, SightHits, length, mask, QueryTriggerInteraction.Ignore);
        bool clear = true;
        for (int i = 0; i < n; i++)
        {
            var c = SightHits[i].collider;
            SightHits[i] = default;
            if (!clear || c == null) continue;
            if (c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<Pickup>() != null) continue;
            clear = false;
        }
        return clear;
    }

    private static void MoveTo(Bound b, Vector3 point, Vector3 velocity)
    {
        var root = b.Entity.transform;
        root.position = point;
        b.Body.position = point;
        b.Body.velocity = velocity;
        b.LastPosition = point;
        b.Entity.ForcePositionSync();
    }

    // Where a hand holds things.
    public static Vector3 Hand(Controller hand) => hand.GripPoint != null ? hand.GripPoint.position : hand.transform.position;

    // The damage multiplier for how far it has flown.
    public static float DistanceMultiplier(Bound b)
    {
        var f = b.Flight;
        float span = Mathf.Max(0.01f, f.DamageFullMeters - f.DamageStartMeters);
        float t = Mathf.Clamp01((b.Distance - f.DamageStartMeters) / span);
        return 1f + t * (f.DamageMax(b.Empowered) - 1f);
    }
}
