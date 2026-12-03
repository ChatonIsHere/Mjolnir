using System.Collections.Generic;
using System.Text;
using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

// Ragnarok: an event an admin starts and stops from the tablet. A storm sets in (Thor's lightning stronger, charging
// faster), the legendary hammers glow with a charge that doesn't fade, and waves of creatures come down on bolts of
// lightning in a ring round where the admin stood. It ends after the last wave falls, or when an admin stops it; its
// creatures can be cleared up at any time.
internal static class Ragnarok
{
    private const int Waves = 5, MostAlive = 30, MostPerWave = 10;
    // Seconds before the first wave and between waves; how often the legendaries are kept charged.
    private const float FirstWave = 12f, WaveSeconds = 40f, LegendSeconds = 3f;
    // The ring they come down in (m from the centre), how wide it is, and the least charge a legendary keeps.
    private const float Ring = 22f, RingWidth = 8f, LegendCharge = 0.25f;
    // Turabada, Babu, Gotera (prefab hashes: their names don't look up).
    private static readonly uint[] Kinds = { 13804, 9140, 9466 };
    private static readonly HashSet<uint> Spawned = new();
    private static readonly List<uint> Gone = new();
    private static readonly StringBuilder Ids = new();
    private static readonly int Ground = LayerMask.GetMask("Terrain");
    private static Vector3 _centre;
    private static int _wave;
    private static float _nextWave, _nextLegend, _nextPrune, _strikeAt;
    private static string _strike;

    public static bool Running { get; private set; }
    public static int Alive => Spawned.Count;

    public static string Status() => Running
        ? $"Ragnarok: wave {_wave} of {Waves}, {Spawned.Count} of its creatures alive, next wave in {Mathf.Max(0f, _nextWave - Time.time):F0} s."
        : $"No Ragnarok. {Spawned.Count} of its creatures still about.";

    public static string Start(Player admin)
    {
        if (Running) return Status();
        var pc = admin?.PlayerController;
        if (pc == null) return "You have no body to centre it on.";
        Running = true;
        _centre = pc.PlayerFeetPosition;
        _wave = 0;
        _nextWave = Time.time + FirstWave;
        _nextLegend = 0f;
        Storm.Pretend(1f);
        Warn($"Ragnarok! A storm rolls in and the first wave comes in {FirstWave:F0} seconds. Legendary hammers glow; Thor's lightning is at its strongest.");
        Core.Log.Msg($"{admin.UserInfo.Username} started Ragnarok at {_centre:F0}.");
        return $"Ragnarok started round you: {Waves} waves, {WaveSeconds:F0} s apart.";
    }

    public static string Stop(string by)
    {
        if (!Running) return Status();
        End($"{by} stopped Ragnarok");
        return $"Ragnarok stopped. {Spawned.Count} of its creatures still about (Clear up removes them).";
    }

    public static string Clear()
    {
        int n = 0;
        foreach (var id in Spawned)
        {
            var e = NetworkSceneManager.Current?.GetEntity(id);
            if (e == null || e.IsBeingDestroyed) continue;
            Core.Guard("ragnarok clear", () => (e.PrefabRoot ?? e).SceneDestroy());
            n++;
        }
        Spawned.Clear();
        Core.Log.Msg($"Ragnarok: cleared up {n} creatures.");
        return $"Cleared up {n} of Ragnarok's creatures.";
    }

    private static void End(string why)
    {
        Running = false;
        Storm.Pretend(-1f);
        Warn("The storm passes. Ragnarok is over.");
        Core.Log.Msg($"Ragnarok ended: {why}.");
    }

    public static void Tick()
    {
        float now = Time.time;
        if (Spawned.Count > 0 && now >= _nextPrune)
        {
            _nextPrune = now + 2f;
            Prune();
        }
        // A wave's bolts come once its creatures are in every game.
        if (_strike != null && now >= _strikeAt)
        {
            Wire.SendToAll(WireKind.StormStrike, 0, true, text: _strike);
            _strike = null;
        }
        if (!Running) return;
        if (now >= _nextLegend)
        {
            _nextLegend = now + LegendSeconds;
            foreach (var b in Hammers.All)
            {
                if (b.Entity == null || !(b.Stormbreaker || b.Gungnir || Tassel.IsTrueMjolnir(b))) continue;
                b.Overcharge = Mathf.Max(b.Overcharge, LegendCharge);
                b.OverchargedUntil = now + Config.OverchargeSeconds;
                Binding.SendCharge(b);
            }
        }
        if (_wave >= Waves)
        {
            if (Spawned.Count == 0) End("its last wave fell");
            return;
        }
        if (now < _nextWave) return;
        _nextWave = now + WaveSeconds;
        _wave++;
        Wave(_wave);
    }

    // Wave k: more Turabada, then Babu, then Gotera from the third, as long as not too many are about.
    private static void Wave(int k)
    {
        Ids.Clear();
        int room = Mathf.Min(MostPerWave, MostAlive - Spawned.Count), made = 0;
        int[] counts = { 1 + k, k, Mathf.Max(0, k - 2) };
        for (int kind = 0; kind < Kinds.Length; kind++)
        {
            var prefab = PrefabManager.GetPrefab(Kinds[kind]);
            if (prefab == null)
            {
                Core.Log.Warning($"Ragnarok: no creature prefab {Kinds[kind]}.");
                continue;
            }
            for (int i = 0; i < counts[kind] && made < room; i++)
            {
                if (!Spot(out var at)) continue;
                var e = SpawnHelper.Spawn(prefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                if (e == null) continue;
                // Never saved: a restart takes them away with the event.
                if (e.Prefab != null) e.Prefab.SaveMode = ATT.Saving.SaveMode.Ignore;
                Spawned.Add(e.Identifier);
                if (Ids.Length > 0) Ids.Append(',');
                if (made < 6) Ids.Append(e.Identifier);
                made++;
            }
        }
        // They come down on lightning.
        if (Ids.Length > 0)
        {
            _strike = Ids.ToString().TrimEnd(',');
            _strikeAt = Time.time + 0.5f;
        }
        Warn(k == Waves ? $"The last wave: {made} creatures." : $"Wave {k} of {Waves}: {made} creatures.");
        Core.Log.Msg($"Ragnarok wave {k}: {made} creatures ({Spawned.Count} alive).");
    }

    // A point on the ground somewhere in the ring.
    private static bool Spot(out Vector3 at)
    {
        for (int tries = 0; tries < 6; tries++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f), r = Ring + Random.Range(-RingWidth, RingWidth) * 0.5f;
            var above = _centre + new Vector3(Mathf.Cos(angle) * r, 60f, Mathf.Sin(angle) * r);
            if (!Physics.Raycast(above, Vector3.down, out var hit, 120f, Ground, QueryTriggerInteraction.Ignore)) continue;
            at = hit.point + Vector3.up * 0.3f;
            return true;
        }
        at = default;
        return false;
    }

    private static void Prune()
    {
        Gone.Clear();
        foreach (var id in Spawned)
        {
            var e = NetworkSceneManager.Current?.GetEntity(id);
            var health = e == null || e.IsBeingDestroyed ? null : e.GetComponentInChildren<HealthObject>();
            if (health == null || health.Health <= 0f) Gone.Add(id);
        }
        foreach (var id in Gone) Spawned.Remove(id);
        Gone.Clear();
    }

    // Every player hears it: an event line (Note with On) at the top of the Mjolnir app, and, if the Heimdall mod is
    // here, Heimdall says it (on screen for everyone, aloud for players with its client), through its console command.
    private static void Warn(string text)
    {
        foreach (var p in Player.AllPlayers)
            if (p is Player player && player.UserInfo != null) Wire.Send(player, WireKind.Note, 0, true, text);
        Core.Guard("heimdall say", () => Alta.Console.CommandService.Handle($"heimdall say all \"{text.Replace('"', '\'')}\"")
            .ContinueWith(t =>
            {
                var error = t.IsFaulted ? t.Exception?.GetBaseException() : t.Result?.Exception;
                if (error != null && !_noHeimdall)
                {
                    _noHeimdall = true;
                    Core.Log.Msg($"Ragnarok: Heimdall didn't say it ({error.Message.Split('\n')[0].Trim()}); the Mjolnir app shows it.");
                }
            }));
    }

    private static bool _noHeimdall;
}
