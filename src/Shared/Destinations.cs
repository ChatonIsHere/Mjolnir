using UnityEngine;

namespace Runeforged;

// Where Hofund can send everyone on the Bifrost bridge. Each has a sphere to aim at (the place and a margin round it) and
// a spot to land on, with everyone spread round it. Shared: the client lights up what's aimed at, the server sends.
internal sealed class Destination
{
    public string Id, Name;
    public Vector3 Aim;      // the middle of what to point at
    public float Radius;     // how big that is
    public Vector3 Landing;  // where to put people (open ground)
    public float Spread;     // how far round it they're spread
}

internal static class Destinations
{
    // Pointing this many degrees past a sphere's edge still counts (from the bridge, a few degrees is the general
    // direction); pointing more than UpAngle above level means "back where we were".
    public const float Slack = 3f, UpAngle = 60f;

    // Guesses for now: replace the landings with open spots stood on in game.
    public static readonly Destination[] All =
    {
        new() { Id = "spawn", Name = "the spawn", Aim = new Vector3(-646f, 128f, 210f), Radius = 25f, Landing = new Vector3(-646f, 128f, 210f), Spread = 6f },
        // A guess: somewhere off the spawn toward the town's forges.
        new() { Id = "smithy", Name = "the smithy", Aim = new Vector3(-630f, 128f, 185f), Radius = 18f, Landing = new Vector3(-630f, 128f, 185f), Spread = 5f },
        // The foot of the climbing tower ("Outside Tower").
        new() { Id = "tower", Name = "the climbing tower", Aim = new Vector3(-880f, 600f, -1740f), Radius = 70f, Landing = new Vector3(-892f, 565f, -1714f), Spread = 6f },
    };

    public static Destination Find(string id)
    {
        foreach (var d in All)
            if (d.Id == id) return d;
        return null;
    }

    // Pointing well up: back where the Bifrost took everyone from.
    public static bool Up(Vector3 dir) => Mathf.Asin(Mathf.Clamp(dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg > UpAngle;

    // The destination pointed at from here, the one nearest the middle of the aim (for its size) when several are; null
    // when none is.
    public static Destination Aimed(Vector3 from, Vector3 dir)
    {
        Destination best = null;
        float bestShare = 1f;
        foreach (var d in All)
        {
            var to = d.Aim - from;
            float distance = to.magnitude;
            if (distance < 1f) continue;
            float edge = Mathf.Asin(Mathf.Clamp01(d.Radius / distance)) * Mathf.Rad2Deg + Slack;
            float share = Vector3.Angle(dir, to) / edge;
            if (share <= bestShare)
            {
                bestShare = share;
                best = d;
            }
        }
        return best;
    }
}
