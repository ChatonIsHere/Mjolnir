using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// Holding Hofund where it can send (the server says when: on the Bifrost bridge, or with a mini Bifrost open), hold the
// trigger: every destination shows as a beacon through walls and terrain, for us alone, and a beam runs along the
// blade. The one it points at lights up. Let go of the trigger to send everyone there; pointed straight up (a gold
// beam), back; at a player, with a rank III Hofund, to them (Rally). Let go pointing at nothing and nothing happens
// (unless Rally finds a player). The server checks everything before anyone goes.
internal static class HofundAim
{
    // A target still counts this long after the aim slips off it (a hand wobbling at a beacon's edge).
    private const float SendAgainSeconds = 3f, StickySeconds = 0.25f;
    private static readonly Color Cyan = new(0.45f, 0.95f, 1f, 0.9f), Gold = new(1f, 0.85f, 0.35f, 0.9f), Faint = new(1f, 1f, 1f, 0.25f);

    private static bool _on, _holding;
    private static float _sentAt = -10f, _aimedAt = -10f;
    private static string _aimed, _sticky;
    private static readonly Pickup[] Held = new Pickup[2];
    private static readonly CraftingPart[] Blade = new CraftingPart[2];
    private static LineRenderer _beam;
    // Each destination's beacon (Runeworks), and which is lit.
    private static readonly int[] Beacons = new int[Destinations.All.Length];
    private static string _lit;

    public static void Set(bool on)
    {
        _on = on;
        if (!on) Show(false);
    }

    public static void Tick()
    {
        var pc = PlayerController.Current;
        if (!_on || pc == null || pc.NetworkPlayer == null)
        {
            Show(false);
            return;
        }
        Controller hand = null;
        Pickup item = null;
        CraftingPart blade = null;
        var hands = new[] { pc.RightController, pc.LeftController };
        for (int i = 0; i < 2; i++)
        {
            var top = HofundSword.Held(hands[i]);
            if (top != Held[i])
            {
                Held[i] = top;
                Blade[i] = top == null ? null : HofundSword.BladeOf(top);
            }
            if (Blade[i] == null || hand != null) continue;
            hand = hands[i];
            item = Held[i];
            blade = Blade[i];
        }
        bool pulling = hand?.PlayerInput?.RawInput != null && hand.PlayerInput.RawInput.GrabAssist.State;
        if (hand == null || (!pulling && !_holding))
        {
            Show(false);
            return;
        }
        var middle = HofundSword.Middle(blade);
        var dir = HofundSword.Pointing(item, blade);
        string target = null;
        if (Destinations.Up(dir))
        {
            Beam(middle, middle + dir * 15f, Gold);
            target = "back";
        }
        else if (Destinations.Aimed(middle, dir) is { } d)
        {
            Beam(middle, middle + dir * Mathf.Min(Vector3.Distance(middle, d.Aim), 500f), Cyan);
            target = d.Id;
        }
        else Beam(middle, middle + dir * 40f, Faint);
        // Logged as it changes, to see what the sword picks.
        if (target != _aimed)
        {
            _aimed = target;
            Core.Log.Msg($"Hofund: aiming at {target ?? "nothing"}.");
        }
        if (target != null)
        {
            _sticky = target;
            _aimedAt = Time.time;
        }
        else if (Time.time - _aimedAt <= StickySeconds) target = _sticky;
        if (pulling)
        {
            _holding = true;
            Light(target);
            return;
        }
        // Let go: send, once in a while.
        Show(false);
        if (Time.time - _sentAt <= SendAgainSeconds) return;
        _sentAt = Time.time;
        Wire.SendToServer(pc.NetworkPlayer, WireKind.Hofund, 0, true, target ?? "player");
        Core.Log.Msg(target == null ? "Hofund: let go aiming at no destination (a player, for Rally)."
            : target == "back" ? "Hofund: everyone goes back." : $"Hofund: everyone goes to {Destinations.Find(target)?.Name}.");
    }

    private static void Show(bool on)
    {
        if (_beam != null) _beam.enabled = on;
        if (on) return;
        _holding = false;
        _aimed = null;
        _sticky = null;
        _aimedAt = -10f;
        for (int i = 0; i < Beacons.Length; i++)
        {
            if (Beacons[i] != 0) Runeworks.Fx.Stop(Beacons[i]);
            Beacons[i] = 0;
        }
        _lit = null;
    }

    // Every destination's beacon up, the one aimed at lit (shown again when that changes). Shown for a long while
    // rather than held: Runeworks draws held effects only near the player, and these are far off.
    private static void Light(string aimed)
    {
        for (int i = 0; i < Beacons.Length; i++)
        {
            var d = Destinations.All[i];
            bool lit = d.Id == aimed, was = d.Id == _lit;
            if (Beacons[i] != 0 && lit == was) continue;
            if (Beacons[i] != 0) Runeworks.Fx.Stop(Beacons[i]);
            string name = char.ToUpperInvariant(d.Name[0]) + d.Name.Substring(1);
            Beacons[i] = Runeworks.Fx.Show("beacon", d.Landing, new Runeworks.FxOptions { Duration = 600f, Pattern = name, Strength = lit ? 1f : 0f });
        }
        _lit = aimed;
    }

    private static void Beam(Vector3 from, Vector3 to, Color colour)
    {
        if (_beam == null)
        {
            var go = new GameObject("Runeforged Hofund beam");
            Object.DontDestroyOnLoad(go);
            _beam = go.AddComponent<LineRenderer>();
            _beam.material = new Material(Shader.Find("Sprites/Default"));
            _beam.positionCount = 2;
            _beam.startWidth = 0.02f;
            _beam.endWidth = 0.15f;
            _beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _beam.receiveShadows = false;
        }
        _beam.enabled = true;
        _beam.startColor = colour;
        _beam.endColor = new Color(colour.r, colour.g, colour.b, colour.a * 0.3f);
        _beam.SetPosition(0, from);
        _beam.SetPosition(1, to);
    }
}
