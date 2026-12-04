using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Alta.Impact;
using Alta.Networking;
using HarmonyLib;
using UnityEngine;

namespace Runeforged;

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
    // A storm made up from the console (mjolnir storm), or below 0 for TownRain's own.
    private static float _pretend = -1f;
    private static readonly StringBuilder Ids = new();
    private static readonly List<uint> Added = new();
    // How often one hammer can call the storm down (a flurry of swings calls it once).
    private const float StrikeEvery = 1f;

    // 0 for none, up to 1 at the height of a rain storm (snow counts StormSnowShare of that).
    public static float Strength { get; private set; }

    // TownRain is installed (or its storm can be read at all).
    public static bool Weather
    {
        get
        {
            if (!_looked) Look();
            return _weather != null || _status != null;
        }
    }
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
        string what = "a made-up storm";
        Strength = _pretend >= 0f ? _pretend : Read(now, out what);
        What = what;
        int step = Mathf.RoundToInt(Strength * 4f);
        if (step == _logged) return;
        _logged = step;
        if (_weather != null || _status != null)
            Core.Log.Msg(Strength > 0f ? $"TownRain: {what}; Thor's lightning x{Boost:F2}." : "TownRain: clear skies; Thor's lightning as usual.");
    }

    // The true Mjolnir striking something alive in a storm, thrown or in the hand: lightning from the sky onto what was
    // struck, and onto up to three others nearby (one at the storm's edges), each under open sky and in sight of it.
    public static void Strike(Bound b, Vector3 at, HealthObject struck)
    {
        // Storm call: the true Mjolnir's from rank III.
        if (Strength <= 0f || Config.StormStrikeDamage <= 0f || b.Tool == null || b.Entity == null || !Tassel.IsTrueMjolnir(b) || b.Rank < 3) return;
        float now = Time.time;
        if (now < b.NextStormStrike) return;
        b.NextStormStrike = now + StrikeEvery;
        int bolts = 1 + Mathf.RoundToInt(2f * Strength);
        float reach = Config.StormStrikeMeters * Reach;
        float damage = b.Tool.Damage * Blast.HeadDamage(b) * Config.StormStrikeDamage * Boost;
        // From inside what was struck, so the sight line to the next doesn't stop on its own skin. Find skips what's
        // in Targeted, so what this picks (and the struck one) go in for the search and come out after.
        var entity = struck != null ? struck.Entity : null;
        var body = entity != null ? entity.GetComponentInChildren<Collider>() : null;
        var from = body != null ? body.bounds.center : at;
        Added.Clear();
        if (entity != null && b.Targeted.Add(entity.Identifier)) Added.Add(entity.Identifier);
        if (entity?.PrefabRoot != null && b.Targeted.Add(entity.PrefabRoot.Identifier)) Added.Add(entity.PrefabRoot.Identifier);
        Ids.Clear();
        int looked = 0;
        // What was struck first, so a storm shows even with no one else about.
        var root = entity?.PrefabRoot ?? entity;
        bool self = root != null && !Foes.Shielded(b, struck) && Sky.Open(Above(root, from));
        if (self)
        {
            Core.Guard("storm strike", () => struck.DetectImpact(new ImpactHitWithTool(b.Tool, ImpactType.Explosive, null, default, damage, damage, 1f, 1f)));
            Ids.Append(entity.Identifier);
        }
        int others = 0;
        for (int tries = 0; others < bolts && tries < bolts + 3; tries++)
        {
            var t = Targets.Find(b, from, Vector3.forward, b.Flight, reach, 180f);
            if (t == null) break;
            looked++;
            if (b.Targeted.Add(t.Id)) Added.Add(t.Id);
            if (t.Health == null || !Sky.Open(Above(t.Entity.PrefabRoot ?? t.Entity, t.Aim))) continue;
            Core.Guard("storm strike", () => t.Health.DetectImpact(new ImpactHitWithTool(b.Tool, ImpactType.Explosive, null, default, damage, damage, 1f, 1f)));
            if (Ids.Length > 0) Ids.Append(',');
            Ids.Append(t.Id);
            others++;
        }
        foreach (var id in Added) b.Targeted.Remove(id);
        Added.Clear();
        if (Ids.Length == 0)
        {
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s Mjolnir hit in a storm, but neither it nor any of {looked} others within {reach:F0} m was under open sky.");
            return;
        }
        Wire.SendToAll(WireKind.StormStrike, b.Entity.Identifier, true, text: Ids.ToString());
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s Mjolnir called the storm down on {(self ? "what it hit and " : "")}{others} more "
            + $"({looked} looked at within {reach:F0} m, {damage:F2} each, {What}).");
    }

    // Just over the top of it: its own head and back aren't its roof.
    public static Vector3 Above(NetworkEntity root, Vector3 aim)
    {
        float top = aim.y;
        foreach (var c in root.GetComponentsInChildren<Collider>())
            if (c != null && !c.isTrigger) top = Mathf.Max(top, c.bounds.max.y);
        return new Vector3(aim.x, top + 0.2f, aim.z);
    }

    public static void Pretend(float strength)
    {
        _pretend = strength < 0f ? -1f : Mathf.Clamp01(strength);
        _next = 0f;
        Tick();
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
