using Alta.Crafting;
using UnityEngine;

namespace Runeforged;

// Holding Hofund on the Bifrost bridge (the server says when): a beam runs along the blade, and the destination it points
// at lights up, for us alone. Pull the trigger to send everyone on the bridge there; point the sword straight up (a gold
// beam) and pull it to send everyone back; at a player, with a rank III Hofund, to them (Rally). The server checks
// everything before anyone goes.
internal static class HofundAim
{
    // How far a highlight is drawn at most (past it, a smaller one nearer, the same size in view).
    // A target still counts this long after the aim slips off it (a hand wobbling at a sphere's edge).
    private const float DrawWithin = 500f, SendAgainSeconds = 3f, StickySeconds = 0.25f;
    private static readonly Color Cyan = new(0.45f, 0.95f, 1f, 0.9f), Gold = new(1f, 0.85f, 0.35f, 0.9f), Faint = new(1f, 1f, 1f, 0.25f);

    private static bool _on, _wasPulling;
    private static float _sentAt = -10f, _aimedAt = -10f;
    private static string _aimed, _sticky;
    private static readonly Pickup[] Held = new Pickup[2];
    private static readonly CraftingPart[] Blade = new CraftingPart[2];
    private static LineRenderer _beam;
    private static Transform _sphere;
    private static Material _sphereMaterial;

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
        if (hand == null)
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
            Highlight(null, middle);
            target = "back";
        }
        else if (Destinations.Aimed(middle, dir) is { } d)
        {
            Beam(middle, middle + dir * Mathf.Min(Vector3.Distance(middle, d.Aim), DrawWithin), Cyan);
            Highlight(d, middle);
            target = d.Id;
        }
        else
        {
            Beam(middle, middle + dir * 40f, Faint);
            Highlight(null, middle);
        }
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
        bool pulling = hand.PlayerInput?.RawInput != null && hand.PlayerInput.RawInput.GrabAssist.State;
        if (pulling && !_wasPulling && Time.time - _sentAt > SendAgainSeconds)
        {
            // Aiming at no destination: maybe at a player (Rally, rank III); the server looks.
            _sentAt = Time.time;
            Wire.SendToServer(pc.NetworkPlayer, WireKind.Hofund, 0, true, target ?? "player");
            Core.Log.Msg(target == null ? "Hofund: pulled the trigger aiming at no destination (a player, for Rally)."
                : target == "back" ? "Hofund: everyone on the Bifrost goes back." : $"Hofund: everyone on the Bifrost goes to {Destinations.Find(target)?.Name}.");
        }
        _wasPulling = pulling;
    }

    private static void Show(bool on)
    {
        if (_beam != null) _beam.enabled = on;
        if (_sphere != null) _sphere.gameObject.SetActive(on);
        _wasPulling = false;
        _aimed = null;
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

    // A see-through sphere over the destination aimed at (or nothing). A far one is drawn nearer and smaller, so it
    // isn't cut off by the view distance and looks the same.
    private static void Highlight(Destination d, Vector3 eye)
    {
        if (d == null)
        {
            if (_sphere != null) _sphere.gameObject.SetActive(false);
            return;
        }
        if (_sphere == null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(go.GetComponent<Collider>());
            Object.DontDestroyOnLoad(go);
            _sphereMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.18f) };
            var renderer = go.GetComponent<Renderer>();
            renderer.material = _sphereMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _sphere = go.transform;
        }
        var to = d.Aim - eye;
        float distance = to.magnitude, scale = distance > DrawWithin ? DrawWithin / distance : 1f;
        _sphere.gameObject.SetActive(true);
        _sphere.position = eye + to * scale;
        _sphere.localScale = Vector3.one * (2f * d.Radius * scale);
    }
}
