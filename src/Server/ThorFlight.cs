using System.Globalization;
using UnityEngine;

namespace Runeforged;

// Spinning a strapped hammer, and Thor flight. The owner's client measures how its hand circles while holding the
// hammer by a strapped handle (momentum 0-1) and asks to launch when a hard thrust upward follows. The server checks
// the skill, the strap, the hold and the spin it was told of, picks the launch, and watches the flight: creatures in
// the way are hurt, and letting go ends it. A thrust in the air spends some of Thor's charge to launch again the way it
// thrust (a boost). The flyer's own game moves their body, as the game has players move themselves, and steers it where
// the hammer arm points; the server knows who is flying and since when, for anything that checks movement.
internal static class ThorFlight
{
    // How long after the spin was last full a thrust still launches.
    private const float ThrustWindow = 1.5f;
    // How long the last spin counts for a throw let go mid-spin.
    private const float SpinLapse = 0.4f;
    private const float SweepEvery = 0.1f, SweepMeters = 1.4f;
    // The launch climbs at least this much (degrees), and no more than the most.
    private const float LeastClimb = 15f, MostClimb = 70f;

    public static void Start() => Wire.FromClient += (player, m) =>
    {
        var kind = (WireKind)m.Kind;
        if (kind is not (WireKind.Spin or WireKind.Launch) || player?.UserInfo == null) return;
        var b = Hammers.OfOwner(player.UserInfo.Identifier);
        if (b == null || b.Entity == null || b.Entity.Identifier != m.Entity) return;
        if (kind == WireKind.Spin)
        {
            Spun(b, m.Level / 100f);
            Show(b, player, m.Text);
        }
        else if (m.On) Launch(b, player, m.Text);
        else if (b.FlightPlayer == player)
        {
            End(b, "landed");
            // Landing with a charge: a Thunderclap where they land.
            if (b.Overcharged && !b.Stormbreaker && player.PlayerController is { } pc) Clap.Go(b, pc.PlayerFeetPosition);
        }
    };

    // The spin now, as the owner's game measures it. It counts only while the strapped hammer is in their hand.
    public static void Spun(Bound b, float momentum)
    {
        if (!b.Tassel || !Weight.HeldBy(b, b.Owner)) momentum = 0f;
        momentum = Mathf.Clamp01(momentum);
        float now = Time.time;
        b.SpinMomentum = momentum;
        if (momentum > 0.05f)
        {
            b.SpinLast = momentum;
            b.SpinSeen = now;
        }
        if (momentum >= Config.FlightMinMomentum) b.SpinFullAt = now;
    }

    // Everyone else is told, so their games draw it whirling round the spinner's hand.
    private static void Show(Bound b, Player spinner, string axis)
    {
        uint level = (uint)Mathf.RoundToInt(b.SpinMomentum * 100f);
        foreach (var p in Player.AllPlayers)
            if (p is Player other && other != spinner && other.UserInfo != null)
                Wire.Send(other, WireKind.SpinShow, b.Entity.Identifier, level > 0, TryVector(axis, out _) ? axis : "0,1,0", level);
    }

    // How spun up it was a moment ago (its game reports the spin stopping as the hand lets go).
    public static float Momentum(Bound b) => Time.time - b.SpinSeen <= SpinLapse ? b.SpinLast : 0f;

    public static bool Flying(Bound b) => b.FlightPlayer != null;

    public static void Launch(Bound b, Player player, string text)
    {
        var pc = player.PlayerController;
        string no = !b.Tassel ? "the hammer has no strap"
            : !(Skill.OwnsSlot(player, Skill.FlightSlot) || Odin.IsOn(player)) ? $"they don't have {Skill.FlightName}"
            : !Weight.HeldBy(b, b.Owner) ? "it isn't in their hand"
            : b.FlightPlayer == player ? null
            : b.FlightPlayer != null ? "someone's already flying with it"
            : b.Flying ? "it's flying"
            : pc == null || !pc.IsAlive || !Recall.Playing(player) ? "they can't now"
            : Time.time - b.SpinFullAt > ThrustWindow ? "it wasn't spun up first"
            : !TryVector(text, out _) ? "no direction came"
            : null;
        if (no != null)
        {
            Core.Log.Msg($"{b.OwnerName} thrust to fly, but {no}.");
            return;
        }
        if (b.FlightPlayer == player)
        {
            Boost(b, player, text);
            return;
        }
        TryVector(text, out var thrust);
        var direction = Direction(thrust, pc, out float climb);
        float momentum = Mathf.Max(b.SpinLast, Config.FlightMinMomentum);
        float speed = Config.FlightSpeed * Mathf.Lerp(0.75f, 1f, momentum) * b.Flight.SpeedScale;
        var v = direction * speed;
        b.FlightPlayer = player;
        b.FlightStart = Time.time;
        b.NextFlightSweep = 0f;
        b.SpinMomentum = b.SpinLast = 0f;
        b.SpinFullAt = -10f;
        b.Targeted.Clear();
        Wire.Send(player, WireKind.Fly, b.Entity.Identifier, true, string.Format(CultureInfo.InvariantCulture,
            "{0:F2},{1:F2},{2:F2},{3:F2},{4:F1}", v.x, v.y, v.z, Config.FlightGravity, Config.FlightSeconds));
        Core.Log.Msg($"{b.OwnerName} takes flight with their hammer: {speed:F0} m/s, climbing {climb * Mathf.Rad2Deg:F0} degrees.");
    }

    // Whichever way they thrust, it climbs between LeastClimb and MostClimb degrees.
    private static Vector3 Direction(Vector3 thrust, PlayerController pc, out float climb)
    {
        var flat = new Vector3(thrust.x, 0f, thrust.z);
        if (flat.sqrMagnitude < 0.0001f) flat = new Vector3(pc.Head.forward.x, 0f, pc.Head.forward.z);
        if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
        climb = Mathf.Clamp(Mathf.Atan2(thrust.y, new Vector2(thrust.x, thrust.z).magnitude) * Mathf.Rad2Deg, LeastClimb, MostClimb) * Mathf.Deg2Rad;
        return flat.normalized * Mathf.Cos(climb) + Vector3.up * Mathf.Sin(climb);
    }

    // A thrust in the air: some of Thor's charge spent to launch again the way it thrust, at full speed, with the
    // flight's time started over.
    private static void Boost(Bound b, Player player, string text)
    {
        float cost = Mathf.Max(0f, Config.FlightBoostCharge);
        string no = cost > 1f ? "boosts are off" : cost > 0f && b.Overcharge < cost ? $"it has {b.Overcharge:P0} of Thor's charge and a boost takes {cost:P0}"
            : !TryVector(text, out _) ? "no direction came" : null;
        if (no != null)
        {
            Core.Log.Msg($"{b.OwnerName} thrust for a boost in flight, but {no}.");
            return;
        }
        TryVector(text, out var thrust);
        var v = Direction(thrust, player.PlayerController, out float climb) * Config.FlightSpeed * b.Flight.SpeedScale;
        if (cost > 0f)
        {
            b.Overcharge -= cost;
            if (b.Overcharge < 0.01f)
            {
                // EndOvercharge only ends a charge that's still there.
                b.Overcharge = 0.001f;
                Binding.EndOvercharge(b);
            }
            else Binding.SendCharge(b);
        }
        b.FlightStart = Time.time;
        Wire.Send(player, WireKind.Fly, b.Entity.Identifier, true, string.Format(CultureInfo.InvariantCulture,
            "{0:F2},{1:F2},{2:F2},{3:F2},{4:F1}", v.x, v.y, v.z, Config.FlightGravity, Config.FlightSeconds));
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        Core.Log.Msg($"{b.OwnerName} boosts in flight: {v.magnitude:F0} m/s, climbing {climb * Mathf.Rad2Deg:F0} degrees, {b.Overcharge:P0} charge left.");
    }

    // While flying: holding on, in time, and hurting what's in the way.
    public static void Tick(Bound b)
    {
        var player = b.FlightPlayer;
        if (player == null) return;
        if (player.PlayerController == null || !Weight.HeldBy(b, b.Owner))
        {
            End(b, "let go");
            return;
        }
        float now = Time.time;
        if (now - b.FlightStart > Config.FlightSeconds + 1f)
        {
            End(b, "out of time");
            return;
        }
        if (now < b.NextFlightSweep) return;
        b.NextFlightSweep = now + SweepEvery;
        Blast.Sweep(b, Recipes.Parts(b.Pickup, b.Recipe, out var head, out _) && head != null ? head.transform.position : b.Body.worldCenterOfMass, SweepMeters);
    }

    public static void End(Bound b, string why)
    {
        var player = b.FlightPlayer;
        if (player == null) return;
        b.FlightPlayer = null;
        if (b.Entity != null) Wire.Send(player, WireKind.Fly, b.Entity.Identifier, false);
        Core.Log.Msg($"{b.OwnerName}'s flight ended: {why} after {Time.time - b.FlightStart:F1} s.");
    }

    public static void Left(Player player)
    {
        foreach (var b in Hammers.Snapshot())
            if (b.FlightPlayer == player) b.FlightPlayer = null;
    }

    private static bool TryVector(string text, out Vector3 v)
    {
        v = default;
        var parts = (text ?? "").Split(',');
        if (parts.Length < 3) return false;
        var f = new float[3];
        for (int i = 0; i < 3; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i]) || float.IsNaN(f[i]) || float.IsInfinity(f[i])) return false;
        v = new Vector3(f[0], f[1], f[2]);
        return v.sqrMagnitude > 0.0001f;
    }
}
