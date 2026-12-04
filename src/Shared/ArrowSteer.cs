using UnityEngine;

namespace Runeforged;

// A guided arrow's turn, the same on the server (which owns its flight) and in the game showing it (so it flies the
// same path rather than being pulled onto it).
internal static class ArrowSteer
{
    // A hard turn (Seeker's) tightens close in, so it never circles round its target; past it, it stops steering.
    private const float TightenFrom = 200f, MostTurn = 1500f, PassedDegrees = 100f;
    private static int _blocker = -2;

    // Turns a flying arrow's velocity toward `aim` by at most `degreesPerSecond`, keeping its speed. False once the
    // arrow is past it.
    public static bool Toward(Rigidbody body, Vector3 aim, float degreesPerSecond, float dt)
    {
        var v = body.velocity;
        float speed = v.magnitude;
        // The body's own position lags a just-loosed arrow's (spawned and moved this frame).
        var want = aim - body.transform.position;
        if (speed < 1f || want.sqrMagnitude < 0.01f) return true;
        if (Vector3.Angle(v, want) > PassedDegrees) return false;
        float turn = degreesPerSecond;
        if (turn >= TightenFrom) turn = Mathf.Min(MostTurn, Mathf.Max(turn, 1.5f * Mathf.Rad2Deg * speed / want.magnitude));
        var way = Vector3.RotateTowards(v / speed, want.normalized, turn * Mathf.Deg2Rad * dt, 0f);
        body.velocity = way * speed;
        // Point first, as the game keeps it: turned hard, an arrow that lags its way lands side on and doesn't stick.
        body.MoveRotation(Quaternion.LookRotation(way, body.transform.up));
        return true;
    }

    // Where to aim at a creature: its body collider, else its biggest solid one (the first is often an arm or a weapon,
    // and an outstretched arm's box can be the biggest; the volume that keeps players out isn't it), or null.
    public static Collider BodyOf(Component creature)
    {
        if (_blocker == -2) _blocker = LayerMask.NameToLayer("BlockTeleport");
        Collider best = null;
        float most = -1f;
        foreach (var c in creature.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger || c.gameObject.layer == _blocker) continue;
            if (c.name.IndexOf("Body", System.StringComparison.OrdinalIgnoreCase) >= 0) return c;
            var size = c.bounds.size;
            float volume = size.x * size.y * size.z;
            if (volume > most)
            {
                most = volume;
                best = c;
            }
        }
        return best;
    }
}
