using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Mjolnir;

// The weather, from calebv2's TownRain if the server has it (optional): Thor's lightning is stronger in a storm.
// TownRain keeps its storm in private fields, so they're read by name; if a version renames them, its public
// `townweather status` text is read instead, and failing that there's simply no storm.
internal static class Storm
{
    private const float Every = 2f;
    private const int Clear = 0, Snow = 2;
    private static bool _looked;
    private static FieldInfo _weather, _started, _buildup, _steady, _clearing;
    private static MethodInfo _status;
    private static float _next;
    private static int _logged = -1;

    // 0 for none, up to 1 at the height of a rain storm (snow counts StormSnowShare of that).
    public static float Strength { get; private set; }
    public static string What { get; private set; } = "";

    // How much stronger Thor's lightning is now: 1 with no storm.
    public static float Boost => 1f + Config.StormBoost * Strength;

    // For reach and radius: half as much again as damage gets.
    public static float Reach => 1f + 0.5f * Config.StormBoost * Strength;

    public static void Tick()
    {
        float now = Time.realtimeSinceStartup;
        if (now < _next) return;
        _next = now + Every;
        if (!_looked) Look();
        Strength = Read(now, out string what);
        What = what;
        int step = Mathf.RoundToInt(Strength * 4f);
        if (step == _logged) return;
        _logged = step;
        if (_weather != null || _status != null)
            Core.Log.Msg(Strength > 0f ? $"TownRain: {what}; Thor's lightning x{Boost:F2}." : "TownRain: clear skies; Thor's lightning as usual.");
    }

    private static void Look()
    {
        _looked = true;
        var channel = AccessTools.TypeByName("StormChannel");
        if (channel != null && channel.Assembly.GetName().Name.StartsWith("TownRain", StringComparison.OrdinalIgnoreCase))
        {
            _weather = AccessTools.Field(channel, "hostWeather");
            _started = AccessTools.Field(channel, "started");
            _buildup = AccessTools.Field(channel, "buildup");
            _steady = AccessTools.Field(channel, "steady");
            _clearing = AccessTools.Field(channel, "clearing");
            if (_weather == null || _started == null || _buildup == null || _steady == null || _clearing == null) _weather = null;
        }
        var commands = AccessTools.TypeByName("TownWeatherCommands");
        if (commands != null) _status = AccessTools.Method(commands, "Status");
        if (_weather != null || _status != null)
            Core.Log.Msg($"TownRain is here ({(_weather != null ? "its storm read directly" : "its status read")}): storms make Thor's lightning stronger.");
    }

    private static float Read(float now, out string what)
    {
        what = "";
        try
        {
            if (_weather != null) return FromFields(now, out what);
            if (_status != null) return FromStatus(_status.Invoke(null, null) as string, out what);
        }
        catch (Exception e)
        {
            Core.Log.Warning($"Couldn't read TownRain's weather ({e.GetBaseException().Message}); no storm bonus from now on.");
            _weather = null;
            _status = null;
        }
        return 0f;
    }

    // Clouds gathering build up to half, the downpour is full, and it fades as the storm tapers off.
    private static float FromFields(float now, out string what)
    {
        int weather = (int)_weather.GetValue(null);
        what = "";
        if (weather == Clear) return 0f;
        float age = now - (float)_started.GetValue(null);
        int buildup = (int)_buildup.GetValue(null), steady = (int)_steady.GetValue(null), clearing = (int)_clearing.GetValue(null);
        string kind = weather == Snow ? "snow" : "rain";
        float s;
        if (age < buildup)
        {
            s = 0.5f * Mathf.Clamp01(age / Mathf.Max(1, buildup));
            what = $"{kind} clouds gathering";
        }
        else if (age < buildup + steady)
        {
            s = 1f;
            what = $"{kind} falling";
        }
        else
        {
            s = 1f - Mathf.Clamp01((age - buildup - steady) / Mathf.Max(1, clearing));
            what = $"{kind} tapering off";
        }
        return s * (weather == Snow ? Config.StormSnowShare : 1f);
    }

    // "Rain falling. ...", "Snow storm building. ...", "Rain tapering off. ...", "Clear skies. ..."
    private static float FromStatus(string status, out string what)
    {
        what = "";
        if (string.IsNullOrEmpty(status) || status.StartsWith("Clear", StringComparison.OrdinalIgnoreCase)) return 0f;
        bool snow = status.StartsWith("Snow", StringComparison.OrdinalIgnoreCase);
        if (!snow && !status.StartsWith("Rain", StringComparison.OrdinalIgnoreCase)) return 0f;
        float s = status.IndexOf("falling", StringComparison.OrdinalIgnoreCase) >= 0 ? 1f : 0.5f;
        what = status.Split('.')[0].ToLowerInvariant();
        return s * (snow ? Config.StormSnowShare : 1f);
    }
}
