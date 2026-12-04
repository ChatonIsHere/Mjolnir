using System.Globalization;
using Alta.Networking.Scripts.Player;
using UnityEngine;

namespace Runeforged;

// Spinning your strapped hammer: the hand holding it circling steadily builds momentum (0-1), felt in the hand and
// told to the server. Let go mid-spin and the server throws it hard; stop and thrust upward soon after a full spin and
// the server may launch you (Thor flight, FlyView). The hand is measured against the head, so walking doesn't count.
internal static class SpinInput
{
    private const int Size = 48;
    // The circle is judged over this long, and must be this round, this wide and this quick.
    private const float Window = 0.6f, Roundness = 0.75f, LeastRadius = 0.06f, MostRadius = 0.7f, LeastTurns = 1f;
    // Seconds of steady spinning from nothing to full, and from full back to nothing once it stops.
    private const float BuildSeconds = 2.5f, FadeSeconds = 1.2f;
    // A thrust: this fast (m/s), climbing at least this much (degrees), and straight (turned less than this in 0.1 s).
    private const float ThrustSpeed = 2.5f, ThrustClimb = 10f, ThrustStraight = 30f, ThrustWindow = 1.5f, Full = 0.6f;

    private static readonly Vector3[] Points = new Vector3[Size];
    private static readonly float[] Times = new float[Size];
    private static int _count, _next;
    private static uint _entity;
    private static Controller _hand;
    private static float _momentum, _sent, _nextSend, _fullAt = -10f, _nextPulse, _quietUntil;
    private static Vector3 _lastPoint, _velocity, _velocityBefore;
    private static float _lastAt, _velocityBeforeAt;
    private static bool _circling;
    private static Vector3 _normal;

    // For SpinView: the hand and hammer spinning, how far spun up, whether it's circling now, and round which way.
    public static Controller Hand => _hand;
    public static uint Entity => _entity;
    public static float Momentum => _momentum;
    public static bool Spinning => _circling;
    public static Vector3 Normal => _normal;

    public static void Tick()
    {
        var pc = PlayerController.Current;
        var me = pc != null ? pc.NetworkPlayer : null;
        var hand = Strapped(pc, out uint entity);
        if (hand != _hand || entity != _entity) Reset(me, hand, entity);
        if (hand == null || pc.Head == null) return;
        float now = Time.time, dt = Time.deltaTime;
        var point = Flight(hand) - pc.Head.position;
        if (_lastAt > 0f && now > _lastAt)
        {
            var v = (point - _lastPoint) / (now - _lastAt);
            _velocity = Vector3.Lerp(_velocity, v, Mathf.Clamp01((now - _lastAt) / 0.04f));
        }
        if (now - _velocityBeforeAt >= 0.1f)
        {
            _velocityBefore = _velocity;
            _velocityBeforeAt = now;
        }
        _lastPoint = point;
        _lastAt = now;
        Points[_next] = point;
        Times[_next] = now;
        _next = (_next + 1) % Size;
        if (_count < Size) _count++;

        _circling = Circling(now, out float turns);
        float before = _momentum;
        _momentum = _circling
            ? Mathf.Min(1f, _momentum + dt / BuildSeconds * Mathf.Clamp(turns / 2f, 0.5f, 1.5f))
            : Mathf.Max(0f, _momentum - dt / FadeSeconds);
        if (_momentum >= Full) _fullAt = now;
        Feel(hand, before, now);
        Report(me, now);
        if (now >= _quietUntil && !_circling && now - _fullAt <= ThrustWindow && Thrust(out var way))
        {
            Wire.SendToServer(me, WireKind.Launch, _entity, true, string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F2}", way.x, way.y, way.z));
            Core.Log.Msg($"Thrust after a spin: asked to fly ({_velocity.magnitude:F1} m/s).");
            _momentum = 0f;
            _fullAt = -10f;
            _quietUntil = now + 1f;
        }
        // In the air, a thrust asks for a boost (the server spends Thor's charge on it, if there's enough).
        else if (FlyView.Flying && now >= _quietUntil && !_circling && Thrust(out var push))
        {
            Wire.SendToServer(me, WireKind.Launch, _entity, true, string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F2}", push.x, push.y, push.z));
            Core.Log.Msg($"Thrust in flight: asked for a boost ({_velocity.magnitude:F1} m/s).");
            _quietUntil = now + 1f;
        }
    }

    public static void Clear()
    {
        _hand = null;
        _entity = 0;
        _count = 0;
        _momentum = _sent = 0f;
    }

    // The hand holding our own strapped bound hammer, if one is.
    private static Controller Strapped(PlayerController pc, out uint entity)
    {
        entity = 0;
        if (pc == null) return null;
        foreach (var c in new[] { pc.RightController, pc.LeftController })
        {
            if (c?.Interactor?.InteractingWith is not Pickup p) continue;
            var top = p.CraftingPart?.GetTopLevel()?.Pickup ?? p;
            if (top.Entity == null || !BoundView.IsMineStrapped(top.Entity.Identifier)) continue;
            entity = top.Entity.Identifier;
            return c;
        }
        return null;
    }

    private static void Reset(Player me, Controller hand, uint entity)
    {
        if (_entity != 0 && _sent > 0f) Wire.SendToServer(me, WireKind.Spin, _entity, true, level: 0);
        _hand = hand;
        _entity = entity;
        _count = 0;
        _momentum = _sent = 0f;
        _lastAt = 0f;
        _velocity = _velocityBefore = Vector3.zero;
        _fullAt = -10f;
    }

    // Round, steady and quick enough, over the last Window seconds; turns: how many a second.
    private static bool Circling(float now, out float turns)
    {
        turns = 0f;
        int n = 0;
        var centre = Vector3.zero;
        float first = now;
        for (int i = 0; i < _count; i++)
        {
            int k = (_next - 1 - i + Size) % Size;
            if (now - Times[k] > Window) break;
            centre += Points[k];
            first = Times[k];
            n++;
        }
        if (n < 8 || now - first < Window * 0.6f) return false;
        centre /= n;
        var normal = Vector3.zero;
        float crossLength = 0f, radius = 0f;
        for (int i = 0; i < n; i++)
        {
            var a = Points[(_next - 1 - i + Size) % Size] - centre;
            radius += a.magnitude;
            if (i == n - 1) break;
            var b = Points[(_next - 2 - i + Size) % Size] - centre;
            var c = Vector3.Cross(b, a);
            normal += c;
            crossLength += c.magnitude;
        }
        radius /= n;
        if (crossLength < 1e-6f || radius < LeastRadius || radius > MostRadius || normal.magnitude / crossLength < Roundness) return false;
        normal.Normalize();
        _normal = normal;
        // How far the way the hand travels turns (true for a part of a circle too, unlike angles round the centre).
        float swept = 0f;
        for (int i = 0; i < n - 3; i++)
        {
            var a = Vector3.ProjectOnPlane(At(i) - At(i + 2), normal);
            var b = Vector3.ProjectOnPlane(At(i + 1) - At(i + 3), normal);
            swept += Vector3.SignedAngle(b, a, normal);
        }
        turns = Mathf.Abs(swept) / 360f / Mathf.Max(0.05f, now - first);
        return turns >= LeastTurns;
    }

    // The point i samples back from the newest.
    private static Vector3 At(int i) => Points[(_next - 1 - i + Size) % Size];

    // A hard straight push, climbing: the way to fly.
    private static bool Thrust(out Vector3 way)
    {
        way = _velocity;
        float speed = way.magnitude;
        if (speed < ThrustSpeed) return false;
        float climb = Mathf.Asin(Mathf.Clamp(way.y / speed, -1f, 1f)) * Mathf.Rad2Deg;
        if (climb < ThrustClimb) return false;
        return _velocityBefore.sqrMagnitude > 0.25f && Vector3.Angle(_velocityBefore, way) < ThrustStraight;
    }

    // A pulse in the hand every so often while it spins, stronger the more it's spun up, and a thump when it's full.
    private static void Feel(Controller hand, float before, float now)
    {
        if (!Settings.SpinRumble) return;
        if (before < Full && _momentum >= Full)
        {
            hand.TriggerHaptic(0.8f, 0.12f);
            return;
        }
        if (_momentum <= 0.05f || !_circling || now < _nextPulse) return;
        _nextPulse = now + 0.15f;
        hand.TriggerHaptic(0.1f + 0.4f * _momentum, 0.04f);
    }

    private static void Report(Player me, float now)
    {
        bool changed = Mathf.Abs(_momentum - _sent) >= 0.1f || (_momentum == 0f && _sent > 0f) || (_momentum >= 1f && _sent < 1f);
        if (!changed && !(_momentum > 0f && now >= _nextSend)) return;
        _sent = _momentum;
        _nextSend = now + 0.3f;
        Wire.SendToServer(me, WireKind.Spin, _entity, true,
            string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F2}", _normal.x, _normal.y, _normal.z),
            (uint)Mathf.RoundToInt(_momentum * 100f));
    }

    public static Vector3 Flight(Controller c) => c.GripPoint != null ? c.GripPoint.position : c.transform.position;
}

// Thor flight, as the server launched it: our own body carried (Carry) along an arc while we hold the hammer. The arm
// holding it, reached out, steers: the arc bends toward where it points, level only. Whirling it overhead on the way
// down slows the fall (Glide). Walls turn it into a skid along them; ground below ends it; letting go drops us where we
// are (the game's own fall, and its fall damage, from there).
internal static class FlyView
{
    private const float Radius = 0.3f, Low = 0.35f, High = 1.5f, Skid = 0.9f;
    // Steering: the hammer hand this far out from the head, level (m), turns the arc up to this fast (degrees a second).
    private const float SteerReach = 0.3f, SteerDegrees = 60f;
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static bool _on;
    private static uint _entity;
    private static Vector3 _velocity, _feet;
    private static float _gravity, _until;
    private static int _mask = -1;

    public static bool Flying => _on;

    public static void Begin(uint entity, string text)
    {
        var parts = (text ?? "").Split(',');
        if (parts.Length < 5) return;
        var f = new float[5];
        for (int i = 0; i < 5; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i])) return;
        _entity = entity;
        _velocity = new Vector3(f[0], f[1], f[2]);
        _gravity = Mathf.Max(0f, f[3]);
        _until = Time.time + Mathf.Clamp(f[4], 0.5f, 30f);
        var pc = PlayerController.Current;
        if (pc == null) return;
        _feet = pc.PlayerFeetPosition;
        if (!_on) Carry.Begin(pc);
        _on = true;
        Core.Log.Msg($"Flying at {_velocity.magnitude:F0} m/s.");
    }

    // Told by the server (it saw us let go, or time ran out): stop without telling it back.
    public static void Stop() => Finish();

    public static void Clear() => Finish();

    private static void Finish()
    {
        if (!_on) return;
        _on = false;
        Carry.End();
    }

    public static void Tick()
    {
        if (!_on) return;
        var pc = PlayerController.Current;
        // Entity 0: a leap with nothing held (Harpoon's, to a creature too big to drag).
        var hand = pc == null || _entity == 0 ? null : Holding(pc);
        if (pc == null || pc.LocomotionController == null || (hand == null && _entity != 0) || Time.time > _until)
        {
            End(pc, "let go or out of time");
            return;
        }
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        _velocity += Vector3.down * (_gravity * dt);
        if (hand != null) Steer(pc, hand, dt);
        // Whirled overhead on the way down: it falls no faster than a glide.
        if (_velocity.y < 0f && Glide.Overhead(pc, out float spin)) _velocity.y = Mathf.Max(_velocity.y, -Glide.FallFor(spin));
        // Where we are on the arc, kept here and set each frame. Moved far off it sideways by the game (a teleport):
        // the flight is over.
        var feet = _feet;
        var off = pc.PlayerFeetPosition - feet;
        off.y = 0f;
        if (off.sqrMagnitude > 25f)
        {
            End(pc, "moved by the game");
            return;
        }
        var step = _velocity * dt;
        if (Blocked(pc, feet, step, out var hit))
        {
            // Ground under us on the way down: landed, standing on it.
            if (hit.normal.y > 0.6f && _velocity.y < 0f)
            {
                Move(pc, feet + step.normalized * Mathf.Max(0f, hit.distance - 0.02f));
                End(pc, "landed");
                return;
            }
            // Anything else: slide along it.
            _velocity = Vector3.ProjectOnPlane(_velocity, hit.normal) * Skid;
            step = Vector3.ProjectOnPlane(step, hit.normal) * Skid;
            if (Blocked(pc, feet, step, out _)) step = Vector3.zero;
        }
        Move(pc, feet + step);
    }

    // The arc bends toward where the hammer arm points, level only, while it's reached out.
    private static void Steer(PlayerController pc, Controller hand, float dt)
    {
        var arm = SpinInput.Flight(hand) - pc.Head.position;
        arm.y = 0f;
        var flat = new Vector3(_velocity.x, 0f, _velocity.z);
        if (arm.magnitude < SteerReach || flat.sqrMagnitude < 0.01f) return;
        var turned = Vector3.RotateTowards(flat, arm.normalized * flat.magnitude, SteerDegrees * Mathf.Deg2Rad * dt, 0f);
        _velocity = new Vector3(turned.x, _velocity.y, turned.z);
    }

    private static void End(PlayerController pc, string why)
    {
        Finish();
        var me = pc != null ? pc.NetworkPlayer : null;
        Wire.SendToServer(me, WireKind.Launch, _entity, false);
        Core.Log.Msg($"Flight over: {why}.");
    }

    private static void Move(PlayerController pc, Vector3 feet)
    {
        _feet = feet;
        Carry.Move(pc, feet);
    }

    // Something solid in the way of the body (a capsule from the ankles to the chest), not ourselves or the hammer.
    public static bool Blocked(PlayerController pc, Vector3 feet, Vector3 step, out RaycastHit nearest)
    {
        nearest = default;
        float length = step.magnitude;
        if (length < 1e-5f) return false;
        if (_mask == -1) _mask = MaskFor(pc.gameObject.layer);
        int n = Physics.CapsuleCastNonAlloc(feet + Vector3.up * (Low + Radius), feet + Vector3.up * High, Radius, step / length, Hits,
            length + 0.05f, _mask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.collider == null || h.distance <= 0f || h.distance >= best) continue;
            if (h.collider.GetComponentInParent<PlayerController>() == pc) continue;
            var pickup = h.collider.GetComponentInParent<Pickup>();
            if (pickup != null && pickup.Interactors.Count > 0) continue;
            best = h.distance;
            nearest = h;
        }
        return best < float.MaxValue;
    }

    private static int MaskFor(int layer)
    {
        int mask = 0;
        for (int i = 0; i < 32; i++)
            if (!Physics.GetIgnoreLayerCollision(layer, i)) mask |= 1 << i;
        return mask;
    }

    // The hand holding the hammer we fly with.
    private static Controller Holding(PlayerController pc)
    {
        foreach (var c in new[] { pc.RightController, pc.LeftController })
            if (c?.Interactor?.InteractingWith is Pickup p && (p.CraftingPart?.GetTopLevel()?.Pickup ?? p).Entity?.Identifier == _entity)
                return c;
        return null;
    }
}

// Helicopter glide (Stormrider): falling while our strapped hammer whirls over our head, we come down slowly, drifting
// the way we look; the faster the spin, the slower the fall. Carried (Carry) like flight, so the fall only counts from
// where the glide stops: the spin dying, the hand dropping, or ground underfoot.
internal static class Glide
{
    // Overhead: the hand this far above the head (m), spun up at least this much.
    private const float AboveHead = 0.05f, LeastSpin = 0.35f;
    // Falling speed (m/s) at the least spin and at full spin, how fast it eases there, and the drift (m/s).
    private const float FallLeast = 6f, FallFull = 2f, Ease = 12f, Drift = 3f;
    // It starts only falling at least this fast (m/s), with at least this much air below (m).
    private const float StartFall = 1.5f, StartAir = 1f;
    private static bool _on;
    private static Vector3 _feet, _lastFeet;
    private static float _lastAt, _fall;

    // Our strapped hammer whirling over our head, enough to hold us up, and we have Stormrider.
    public static bool Overhead(PlayerController pc, out float spin)
    {
        spin = SpinInput.Momentum;
        var hand = SpinInput.Hand;
        if (hand == null || pc?.Head == null || !SpinInput.Spinning || spin < LeastSpin) return false;
        if (SpinInput.Flight(hand).y < pc.Head.position.y + AboveHead) return false;
        return BoundView.CanRide(SpinInput.Entity);
    }

    // How fast (m/s) a glide falls with this much spin.
    public static float FallFor(float spin) => Mathf.Lerp(FallLeast, FallFull, Mathf.Clamp01((spin - LeastSpin) / (1f - LeastSpin)));

    public static void Tick()
    {
        var pc = PlayerController.Current;
        if (pc == null || pc.LocomotionController == null || FlyView.Flying)
        {
            Stop("flying");
            return;
        }
        float now = Time.time, dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (!_on)
        {
            // The game's own fall, measured at the feet.
            var at = pc.PlayerFeetPosition;
            float vy = _lastAt > 0f && now > _lastAt ? (at.y - _lastFeet.y) / (now - _lastAt) : 0f;
            _lastFeet = at;
            _lastAt = now;
            if (vy > -StartFall || !Overhead(pc, out _) || FlyView.Blocked(pc, at, Vector3.down * StartAir, out _)) return;
            _on = true;
            _feet = at;
            _fall = -vy;
            Carry.Begin(pc);
            Core.Log.Msg($"Gliding (falling at {-vy:F1} m/s).");
        }
        if (!Overhead(pc, out float spin))
        {
            Stop("spin or hand down");
            return;
        }
        // Moved far off our path by the game (a teleport): over.
        var off = pc.PlayerFeetPosition - _feet;
        off.y = 0f;
        if (off.sqrMagnitude > 25f)
        {
            Stop("moved by the game");
            return;
        }
        _fall = Mathf.MoveTowards(_fall, FallFor(spin), Ease * dt);
        var look = new Vector3(pc.Head.forward.x, 0f, pc.Head.forward.z);
        var step = ((look.sqrMagnitude > 0.0001f ? look.normalized * Drift : Vector3.zero) + Vector3.down * _fall) * dt;
        if (FlyView.Blocked(pc, _feet, step, out var hit))
        {
            if (hit.normal.y > 0.6f)
            {
                Carry.Move(pc, _feet + step.normalized * Mathf.Max(0f, hit.distance - 0.02f));
                Stop("landed");
                return;
            }
            step = Vector3.ProjectOnPlane(step, hit.normal);
            if (FlyView.Blocked(pc, _feet, step, out _)) step = Vector3.zero;
        }
        _feet += step;
        Carry.Move(pc, _feet);
    }

    public static void Clear() => Stop(null);

    private static void Stop(string why)
    {
        _lastAt = 0f;
        if (!_on) return;
        _on = false;
        Carry.End();
        if (why != null) Core.Log.Msg($"Glide over: {why}.");
    }
}
