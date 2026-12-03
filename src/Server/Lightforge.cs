using System.Collections.Generic;
using Alta.Blacksmithing;
using Alta.Impact;
using UnityEngine;

namespace Runeforged;

// Lightning forging: a strike with your own Thor-charged hammer on something lying on an anvil. A hot part still being
// forged is finished in that one blow; a spear head and a Rod Long lying together become Gungnir (Gungnir.cs); a
// finished weapon is charged instead, crackling and hitting harder for a while.
// Either spends part of the hammer's charge.
internal static class Lightforge
{
    // How close the head must come, how fast it must be moving (a strike, not a touch), and how hot (glow 0-1) a part
    // must be for the lightning to finish it.
    private const float StrikeMeters = 0.35f, StrikeSpeed = 1.5f, HotGlow = 0.1f;
    // One strike, one effect: the next can't come sooner than this (s).
    private const float Rest = 1f;
    private static readonly Collider[] Found = new Collider[64];
    // Charged weapons (entity id) and when their charge runs out.
    private static readonly Dictionary<uint, float> Charged = new();
    private static readonly List<uint> Over = new();
    private static float _nextLook;

    public static int Count => Charged.Count;

    // Each physics step for a bound hammer: charged, in its owner's hand, striking something on an anvil.
    public static void Tick(Bound b, float dt)
    {
        float now = Time.time;
        if (!b.Overcharged || b.Overcharge < Config.LightForgeCharge || now < b.NextSmith || !Weight.HeldBy(b, b.Owner)
            || !Recipes.Parts(b.Pickup, b.Recipe, out var head, out _) || head == null)
        {
            b.SmithHead = Vector3.zero;
            return;
        }
        var at = head.transform.position;
        float speed = b.SmithHead == Vector3.zero ? 0f : (at - b.SmithHead).magnitude / Mathf.Max(dt, 0.001f);
        b.SmithHead = at;
        if (speed < StrikeSpeed) return;
        // Stormbreaker's own forging takes its blade.
        if (Forge.Candidate(b) && Forge.BladeNear(at, StrikeMeters, needAnvil: true) != null) return;
        var target = OnAnvilNear(b, at);
        if (target != null) Strike(b, target);
    }

    // The strike itself (the console's way in too). False if it did nothing.
    public static bool Strike(Bound b, Pickup target)
    {
        float now = Time.time;
        bool done = Finish(b, target) || Gungnir.Forge(b, target) || Charge(b, target, now);
        if (!done) return false;
        b.NextSmith = now + Rest;
        b.SmithHead = Vector3.zero;
        b.Overcharge -= Config.LightForgeCharge;
        if (b.Overcharge < 0.05f) Stormcall.EndOvercharge(b);
        else Stormcall.SendCharge(b);
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        return true;
    }

    // The loose item the head is striking, if it lies on an anvil (not a bound hammer).
    private static Pickup OnAnvilNear(Bound b, Vector3 at)
    {
        int n = Physics.OverlapSphereNonAlloc(at, StrikeMeters, Found, ~0, QueryTriggerInteraction.Ignore);
        Pickup found = null;
        for (int i = 0; i < n; i++)
        {
            var pickup = Found[i]?.attachedRigidbody?.GetComponentInParent<Pickup>();
            Found[i] = null;
            if (found != null || pickup == null) continue;
            var top = pickup.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
            if (top == b.Pickup || top.IsInteractedWith || top.IsDocked || Hammers.Of(top) != null) continue;
            found = top;
        }
        return found != null && Forge.OnAnvil(found.transform.position) ? found : null;
    }

    // Hot parts still being forged, finished at once.
    private static bool Finish(Bound b, Pickup target)
    {
        int finished = 0;
        foreach (var model in target.GetComponentsInChildren<ForgedModel>())
        {
            if (model == null || model.IsDone || !Hot(model)) continue;
            model.ForceComplete(isPlayingEffects: true);
            finished++;
        }
        if (finished == 0) return false;
        Core.Log.Msg($"{b.OwnerName}'s lightning finished forging {target.name} in one blow.");
        return true;
    }

    private static bool Hot(ForgedModel model)
    {
        foreach (var p in model.ForgedPoints)
            if (p != null && p.Glow >= HotGlow) return true;
        return false;
    }

    // A finished weapon: charged for LightForgeSeconds.
    private static bool Charge(Bound b, Pickup target, float now)
    {
        if (target.Entity == null || target.GetComponentInChildren<ImpactTool>() == null) return false;
        uint id = target.Entity.Identifier;
        Charged[id] = now + Config.LightForgeSeconds;
        Wire.SendToAll(WireKind.Overcharged, id, true, level: 60);
        Core.Log.Msg($"{b.OwnerName}'s lightning charged {target.name} for {Config.LightForgeSeconds:F0} s.");
        return true;
    }

    // From Hits: a charged weapon's hit on something alive does more, with a spark.
    public static void Boost(ImpactDetector detector, ImpactHitWithTool hit)
    {
        var pickup = hit.Tool.Pickup;
        var top = pickup.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
        if (!detector.HasHealth || top.Entity == null || !Charged.TryGetValue(top.Entity.Identifier, out float until) || Time.time >= until) return;
        hit.Multipliers *= Config.LightForgeDamage;
        Wire.SendToAll(WireKind.Shock, top.Entity.Identifier, true);
        if (Config.Debug) Core.Log.Msg($"{top.name}'s lightning charge hits {detector.name} x{Config.LightForgeDamage:F2}.");
    }

    // Once a second: charges that ran out (or whose weapon is gone) end.
    public static void TickAll()
    {
        if (Charged.Count == 0 || Time.time < _nextLook) return;
        _nextLook = Time.time + 1f;
        Over.Clear();
        foreach (var pair in Charged)
            if (Time.time >= pair.Value || NetworkSceneManager.Current?.GetEntity(pair.Key) == null) Over.Add(pair.Key);
        foreach (var id in Over)
        {
            Charged.Remove(id);
            Wire.SendToAll(WireKind.Overcharged, id, false);
        }
        Over.Clear();
    }
}
