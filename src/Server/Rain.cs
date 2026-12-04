using System.Collections.Generic;
using Alta.Networking;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Arrow Rain: an arrow loosed straight up is gone a moment later, and a shower of arrows comes down on the spot its
// archer looked at, credited to them, half of it on the creatures there. The shower's arrows are cleared away after
// LitterSeconds so they don't pile up.
internal static class Rain
{
    private const int Arrows = 10;
    private const float UpSeconds = 0.7f, Height = 22f, Spread = 3f, FallSpeed = 30f, LitterSeconds = 8f;
    private const uint ArrowPrefab = 56460;

    private sealed class Shower
    {
        public Arrow First;
        public Player Archer;
        public PlayerController Credit;
        public Vector3 Spot;
        public float At;
        public Definition Def;
        public int Rank;
    }

    private static readonly List<Shower> Waiting = new();
    private static readonly List<(Arrow arrow, Vector3 velocity, Shower from)> Loose = new();
    private static readonly List<(NetworkEntity entity, float until)> Fallen = new();

    public static int Count => Waiting.Count + Loose.Count + Fallen.Count;

    public static void Start(Arrow arrow, Player archer, Vector3 spot, Definition def, int rank)
    {
        Waiting.Add(new Shower
        {
            First = arrow, Archer = archer, Credit = arrow.Entity.CommonPickup?.LastPlayerInteractor, Spot = spot, At = Time.time + UpSeconds, Def = def, Rank = rank,
        });
        if (Config.Debug) Core.Log.Msg($"{archer.UserInfo?.Username} looses an arrow straight up: Arrow Rain on {spot:F1}.");
    }

    public static void Tick()
    {
        float now = Time.time;
        // Spawned last step: loosed now, downward.
        foreach (var (arrow, velocity, from) in Loose)
        {
            if (arrow == null || arrow.Entity == null) continue;
            var pickup = arrow.Entity.CommonPickup;
            if (pickup != null && from.Credit != null) pickup.LastPlayerInteractor = from.Credit;
            if (arrow.GetComponent<Alta.Impact.ImpactTool>() is { } tool) tool.PlayerOwner = from.Archer;
            arrow.ShootArrowWithVelocity(velocity);
            Archery.Track(arrow, from.Archer, from.Def, from.Rank);
        }
        Loose.Clear();
        for (int i = Waiting.Count - 1; i >= 0; i--)
        {
            var w = Waiting[i];
            if (now < w.At) continue;
            Waiting.RemoveAt(i);
            if (w.First != null && w.First.Entity != null && !w.First.Entity.IsBeingDestroyed) w.First.Entity.SceneDestroy();
            if (w.Archer?.UserInfo == null) continue;
            Fx.Play("rune-circle", w.Spot + Vector3.up * 0.05f, new FxOptions { Pattern = "compass", Duration = 2f, Scale = Spread / 2f, Color = new Color(0.75f, 0.9f, 1f, 1f) });
            // Every other arrow falls on a creature under the shower, if there are any.
            var under = Targets.Near(w.Spot, Spread + 2f, 6f);
            if (Config.Debug) Core.Log.Msg($"Arrow Rain comes down on {w.Spot:F1}, {under.Count} creature(s) under it.");
            for (int n = 0; n < Arrows; n++)
            {
                var off = Random.insideUnitCircle * Spread;
                var at = w.Spot + new Vector3(off.x, Height + Random.Range(0f, 4f), off.y);
                if (n % 2 == 0 && under.Count > 0)
                {
                    var on = Targets.AimAt(under[(n / 2) % under.Count]);
                    var near = Random.insideUnitCircle * 0.3f;
                    at = new Vector3(on.x + near.x, at.y, on.z + near.y);
                }
                var down = (Vector3.down + new Vector3(Random.Range(-0.04f, 0.04f), 0f, Random.Range(-0.04f, 0.04f))).normalized;
                var e = SpawnHelper.Spawn(ArrowPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.LookRotation(down));
                if (e?.GetComponent<Arrow>() is not { } arrow) continue;
                Loose.Add((arrow, down * FallSpeed, w));
                Fallen.Add((e, now + LitterSeconds));
            }
        }
        for (int i = Fallen.Count - 1; i >= 0; i--)
        {
            var (e, until) = Fallen[i];
            if (e == null || e.IsBeingDestroyed) Fallen.RemoveAt(i);
            else if (now >= until)
            {
                Fallen.RemoveAt(i);
                var p = e.CommonPickup;
                if (p == null || (!p.IsInteractedWith && !p.IsDocked)) e.SceneDestroy();
            }
        }
    }
}
