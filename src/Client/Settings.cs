using MelonLoader;
using UnityEngine;

namespace Runeforged;

// The player's own settings, in the client's MjolnirClient preferences and on the Mjolnir tablet app. They only change
// this player's own experience: how calling works for them (the server is told) and what they feel in their hands.
internal static class Settings
{
    private const float ResendSeconds = 30f;
    private static MelonPreferences_Category _cat;
    private static MelonPreferences_Entry<bool> _doubleGrip, _callRumble, _spinRumble, _sight, _lodestone;
    private static Player _toldServer;
    private static float _nextTell;

    public static void Init()
    {
        _cat = MelonPreferences.GetCategory("RuneforgedClient") ?? MelonPreferences.CreateCategory("RuneforgedClient", "Runeforged (client)");
        _doubleGrip = _cat.CreateEntry("DoubleGripCall", true, description: "Call your hammer from anywhere with a quick grip and let go, then grip and hold (if the server allows it).");
        _callRumble = _cat.CreateEntry("CallRumble", true, description: "Feel your hammer coming in the calling hand: two pulses, then a rumble that grows until the catch.");
        _spinRumble = _cat.CreateEntry("SpinRumble", true, description: "Feel the pulses as a strapped hammer spins up.");
        _sight = _cat.CreateEntry("HeimdallSight", true, description: "Holding a rank II Hofund, see creatures and players near you through walls.");
        _lodestone = _cat.CreateEntry("Lodestone", true, description: "With Lodestone, loose ore and gems drift to you while you hold your attuned pick (if the server allows it).");
    }

    public static bool DoubleGrip
    {
        get => _doubleGrip?.Value ?? true;
        set => Set(_doubleGrip, value, tell: true);
    }

    public static bool CallRumble
    {
        get => _callRumble?.Value ?? true;
        set => Set(_callRumble, value);
    }

    public static bool SpinRumble
    {
        get => _spinRumble?.Value ?? true;
        set => Set(_spinRumble, value);
    }

    public static bool Sight
    {
        get => _sight?.Value ?? true;
        set => Set(_sight, value);
    }

    public static bool Lodestone
    {
        get => _lodestone?.Value ?? true;
        set => Set(_lodestone, value, tell: true);
    }

    private static void Set(MelonPreferences_Entry<bool> entry, bool value, bool tell = false)
    {
        if (entry == null) return;
        entry.Value = value;
        _cat.SaveToFile(false);
        if (tell) _nextTell = 0f;
    }

    // The server is told what it needs (the double grip, Lodestone) on joining, on a change, and now and then in case it missed it.
    public static void Tick()
    {
        var me = PlayerController.Current != null ? PlayerController.Current.NetworkPlayer : null;
        if (me == null || (me == _toldServer && Time.time < _nextTell)) return;
        _toldServer = me;
        _nextTell = Time.time + ResendSeconds;
        Wire.SendToServer(me, WireKind.Prefs, (DoubleGrip ? 1u : 0u) | (Lodestone ? 2u : 0u), true);
    }
}
