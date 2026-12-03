using UnityEngine;

namespace Runeforged;

// Stormbreaker's Bifrost carries you: up the column before the swap, and lowered from as high at the other end (the
// same as Heimdall's teleports). Carry moves our body so that it sticks and nothing counts as a fall.
internal static class Lift
{
    // How long to hold at the top waiting for the move, at most.
    private const float HoldSeconds = 4f;
    private static bool _on, _up;
    private static float _start, _seconds, _height;
    private static Vector3 _base, _last;

    public static void Begin(bool up, float seconds, float height)
    {
        var pc = PlayerController.Current;
        if (pc == null || height <= 0f) return;
        _base = pc.PlayerFeetPosition;
        _up = up;
        _seconds = Mathf.Max(0.2f, seconds);
        _height = Mathf.Min(height, 60f);
        _start = Time.time;
        if (!_on) Carry.Begin(pc);
        _on = true;
        _last = _base;
        // Arriving: up in the column at once, then down.
        if (!up) Move(pc, _base + Vector3.up * _height);
    }

    public static void Tick()
    {
        if (!_on) return;
        var pc = PlayerController.Current;
        if (pc == null)
        {
            Finish();
            return;
        }
        float t = (Time.time - _start) / _seconds;
        float k = Mathf.Clamp01(t);
        if (_up)
        {
            // The move came (the game put us somewhere else), or it never did: let go.
            if ((pc.PlayerFeetPosition - _last).sqrMagnitude > 25f || t > 1f + HoldSeconds / _seconds)
            {
                Finish();
                return;
            }
            Move(pc, _base + Vector3.up * (_height * k * k));
        }
        else
        {
            // Fast at first, gently at the end.
            Move(pc, _base + Vector3.up * (_height * (1f - k) * (1f - k)));
            if (k >= 1f) Finish();
        }
    }

    public static void Clear() => Finish();

    private static void Finish()
    {
        if (!_on) return;
        _on = false;
        Carry.End();
    }

    private static void Move(PlayerController pc, Vector3 feet)
    {
        _last = feet;
        Carry.Move(pc, feet);
    }
}
