using System.Collections.Generic;
using System.Globalization;
using Alta.Impact;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// The spear skills (Melee, design section 2), all for an attuned spear:
// - Skewer: a thrown spear that hits a creature that can be stunned sticks in it where it hit and keeps it down, until
//   the spear is pulled out (picked up) or called. The sticking is Drop's (the heavy hammer's pin).
// - Harpoon: calling a spear that's stuck in a creature drags the creature to you, or, if it's too big, leaps you to it.
// - Brace: held with its butt on the ground by your feet and its point up and forward, a creature that runs onto the
//   point is hurt and stopped.
// - Vault: plant one end on the ground ahead of you and push down on it: you're sent up and over, the way you planted
//   it. The flight is FlyView's (Thor flight's), on your own game.
internal static class Spearcraft
{
    // Brace: the butt within this of the ground (m) and of the feet (flat), the shaft rising between these (degrees);
    // a creature this near the point (m), coming onto it this fast (m/s), is hit, then left alone this long (s).
    private const float BraceGround = 0.35f, BraceFeet = 1.2f, BraceLeast = 5f, BraceMost = 60f;
    private const float BraceReach = 0.6f, BraceSpeed = 1.5f, BraceRest = 1.5f, BraceLook = 0.05f;
    // Braced once the pose has held this long (s); once braced, it stays so within this much slack (m, degrees).
    private const float BraceHold = 0.25f, BraceSlackMeters = 0.15f, BraceSlackDegrees = 10f;
    // Vault: the planted end within this of the ground, this far ahead of the feet (flat), and in front (cosine); the
    // hand pushing down this far (m) within PushSeconds, then not again for VaultRest (s).
    private const float PlantGround = 0.3f, PlantNear = 0.5f, PlantFar = 2.2f, PlantAhead = 0.3f;
    private const float PushMeters = 0.12f, PushSeconds = 0.25f, VaultRest = 1.5f, Gravity = 9.8f;
    // Harpoon: dragged in until this near (flat, m), at most this long (s).
    private const float HarpoonNear = 1.8f, HarpoonMostSeconds = 6f;

    private static readonly List<NetworkEntity> Scratch = new();

    public static bool IsSpear(Bound b) => b.Recipe.Head.Kind == HeadKind.Spear;

    private static bool Has(Player p, SkillDef s) => Skills.Has(p, s) || Odin.IsOn(p);

    // Each physics step, for every bound weapon.
    public static void Tick(Bound b)
    {
        if (!IsSpear(b) || (b.Trial && !b.Lent)) return;
        Ranks.TickMark(b);
        if (b.HarpoonBy != null)
        {
            Haul(b);
            return;
        }
        if (b.Flying || !b.Pickup.IsInteractedWith)
        {
            b.Braced = false;
            b.BraceSince = -1f;
            b.PlantedAt = -1f;
            return;
        }
        var holder = Weight.Holder(b);
        if (holder?.UserInfo == null || holder.UserInfo.Identifier != b.Owner || holder.PlayerController is not { IsAlive: true } pc) return;
        if (!Ends(b, out var tip, out var butt)) return;
        if (b.Gungnir && b.Rank >= 3) Ranks.Mark(b, holder, tip, butt);
        float now = Time.time;
        bool pose = Has(holder, Skills.Brace) && Bracing(b, pc, tip, butt, b.Braced);
        if (!pose) b.BraceSince = -1f;
        else if (b.BraceSince < 0f) b.BraceSince = now;
        bool brace = pose && now - b.BraceSince >= BraceHold;
        if (brace != b.Braced)
        {
            b.Braced = brace;
            b.BraceSeen.Clear();
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName} {(brace ? "braces" : "stops bracing")} their spear.");
        }
        if (brace) Brace(b, tip, butt);
        else if (Has(holder, Skills.Vault)) Vault(b, holder, pc, tip, butt);
    }

    // The spear's point and butt: the far ends of its solid colliders along the shaft.
    private static bool Ends(Bound b, out Vector3 tip, out Vector3 butt)
    {
        tip = butt = default;
        if (!Recipes.Parts(b.Pickup, b.Recipe, out var head, out var handle)) return false;
        var mid = Recipes.Middle(handle);
        var axis = Recipes.Middle(head) - mid;
        if (axis.sqrMagnitude < 1e-6f) return false;
        axis.Normalize();
        Flight.Lowest(b, 0f);
        float low = float.MaxValue, high = float.MinValue;
        foreach (var c in b.Solids)
        {
            if (c == null || !c.enabled) continue;
            var bounds = c.bounds;
            float at = Vector3.Dot(bounds.center - mid, axis);
            var e = bounds.extents;
            float reach = Mathf.Abs(e.x * axis.x) + Mathf.Abs(e.y * axis.y) + Mathf.Abs(e.z * axis.z);
            low = Mathf.Min(low, at - reach);
            high = Mathf.Max(high, at + reach);
        }
        if (low >= high) return false;
        tip = mid + axis * high;
        butt = mid + axis * low;
        return true;
    }

    // The butt on the ground by the feet and the shaft rising forward; with slack once already braced.
    private static bool Bracing(Bound b, PlayerController pc, Vector3 tip, Vector3 butt, bool slack)
    {
        float m = slack ? BraceSlackMeters : 0f, d = slack ? BraceSlackDegrees : 0f;
        if (!Flight.Ground(b, butt, 1f, out float y) || butt.y - y > BraceGround + m) return false;
        var feet = pc.PlayerFeetPosition;
        if (Flat(butt - feet).magnitude > BraceFeet + m) return false;
        var shaft = tip - butt;
        float rise = Mathf.Atan2(shaft.y, Flat(shaft).magnitude) * Mathf.Rad2Deg;
        return rise >= BraceLeast - d && rise <= BraceMost + d;
    }

    // Creatures coming onto the point: hurt, stunned and pushed back off it.
    private static void Brace(Bound b, Vector3 tip, Vector3 butt)
    {
        float now = Time.time;
        if (now < b.NextBraceLook) return;
        float dt = now - (b.NextBraceLook - BraceLook);
        b.NextBraceLook = now + BraceLook;
        var axis = (tip - butt).normalized;
        Scratch.Clear();
        Scratch.AddRange(Targets.Near(tip, 3f, 2f));
        foreach (var creature in Scratch)
        {
            var pos = creature.transform.position;
            bool had = b.BraceSeen.TryGetValue(creature.Identifier, out var was);
            b.BraceSeen[creature.Identifier] = new Vector4(pos.x, pos.y, pos.z, had ? was.w : 0f);
            if (!had || now < was.w || dt <= 0f) continue;
            float onto = Vector3.Dot((Vector3)was - pos, axis) / dt;
            if (onto < BraceSpeed || Reach(creature, tip) > BraceReach) continue;
            var health = creature.GetComponentInChildren<HealthObject>();
            if (health == null || health.Health <= 0f || health is PlayerHealth || b.Tool == null) continue;
            b.BraceSeen[creature.Identifier] = new Vector4(pos.x, pos.y, pos.z, now + BraceRest);
            float damage = Config.BraceDamage * Mathf.Clamp(onto / 4f, 0.75f, 1.5f) * Legends.Damage(b.Rank);
            health.DetectImpact(new ImpactHitWithTool(b.Tool, ImpactType.Pierce, null, default, damage, damage, 1f, 1f));
            Stun.Hit(creature, Config.StunSeconds);
            Knockback.Push(b, creature, axis, 1f);
            Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
            RuneMarks.Flare(b.Pickup, Futhark.Algiz);
            Practice.Did(b.Owner, Skills.Brace);
            if (Config.Debug) Core.Log.Msg($"{creature.SafeName} ran onto {b.OwnerName}'s braced spear at {onto:F1} m/s: {damage:F2} before armour.");
        }
        Scratch.Clear();
    }

    // How far the point is from the creature's body.
    private static float Reach(NetworkEntity creature, Vector3 tip)
    {
        float best = float.MaxValue;
        foreach (var c in creature.GetComponentsInChildren<Collider>())
        {
            if (c == null || !c.enabled || c.isTrigger) continue;
            best = Mathf.Min(best, (c.ClosestPoint(tip) - tip).magnitude);
        }
        return best;
    }

    // An end planted on the ground ahead, then the hand pushing down: the vault, the way it was planted.
    private static void Vault(Bound b, Player holder, PlayerController pc, Vector3 tip, Vector3 butt)
    {
        float now = Time.time;
        var end = tip.y < butt.y ? tip : butt;
        var feet = pc.PlayerFeetPosition;
        var ahead = Flat(end - feet);
        var look = Flat(pc.Head.forward);
        bool planted = now >= b.NextVault && Flight.Ground(b, end, 1f, out float y) && end.y - y <= PlantGround
            && ahead.magnitude >= PlantNear && ahead.magnitude <= PlantFar && look.sqrMagnitude > 0.01f
            && Vector3.Dot(ahead.normalized, look.normalized) >= PlantAhead;
        var hand = Hand(b, holder);
        if (!planted || hand == null)
        {
            b.PlantedAt = -1f;
            return;
        }
        var at = Flight.Hand(hand);
        if (b.PlantedAt < 0f || (end - b.Plant).sqrMagnitude > 0.15f * 0.15f)
        {
            b.PlantedAt = now;
            b.Plant = end;
            b.PushFrom = at;
            b.PushFromAt = now;
            return;
        }
        // The highest the hand has been in the last PushSeconds, against where it is now.
        if (at.y > b.PushFrom.y || now - b.PushFromAt > PushSeconds)
        {
            b.PushFrom = at;
            b.PushFromAt = now;
            return;
        }
        float push = b.PushFrom.y - at.y;
        if (push < PushMeters) return;
        b.PlantedAt = -1f;
        b.NextVault = now + VaultRest;
        float k = Mathf.Clamp(push / (PushMeters * 2f), 0.8f, 1.2f);
        var v = ahead.normalized * (Config.VaultSpeed * k) + Vector3.up * Mathf.Sqrt(2f * Gravity * Config.VaultHeight * k);
        Fly(holder, b.Entity.Identifier, v, 3f);
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        RuneMarks.Flare(b.Pickup, Futhark.Ehwaz);
        Practice.Did(b.Owner, Skills.Vault);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName} vaults off their spear ({push:F2} m push): {v.magnitude:F1} m/s.");
    }

    // The holder's hand on the spear.
    private static Controller Hand(Bound b, Player holder)
    {
        foreach (var interactor in b.Pickup.Interactors)
            if (interactor?.Controller is { } c && c.PlayerController?.NetworkPlayer == holder) return c;
        return null;
    }

    // Skewer, from Flight.Struck: a thrown spear that hit a creature that's down sticks in it. False if it can't.
    public static bool Skewer(Bound b, NetworkEntity creature)
    {
        if (!IsSpear(b) || !b.ThrowerHas(Skills.Skewer) || !Stun.Stunned(creature)) return false;
        if (!Drop.Stick(b, creature)) return false;
        RuneMarks.Flare(b.Pickup, Futhark.Ingwaz);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s spear skewers {creature.SafeName}.");
        return true;
    }

    // Harpoon, from Flight.Recall: the caller pulls on a spear stuck in a creature. False: an ordinary call.
    public static bool Harpoon(Bound b, Player caller, Controller hand)
    {
        if (!IsSpear(b) || !b.Resting || b.StandOn == null || caller?.PlayerController == null || !Has(caller, Skills.Harpoon)) return false;
        var creature = b.StandOn;
        if (Knockback.Size(creature) > Config.HarpoonMostSize)
        {
            // Too big to move: the caller goes to it instead, landing short of it.
            var feet = caller.PlayerController.PlayerFeetPosition;
            var to = creature.transform.position;
            var flat = Flat(to - feet);
            float distance = flat.magnitude - 1.5f;
            if (distance < 1f) return true;
            float seconds = Mathf.Clamp(distance / 12f, 0.5f, 1.5f);
            var v = flat.normalized * (distance / seconds) + Vector3.up * ((to.y - feet.y + 0.5f * Gravity * seconds * seconds) / seconds);
            Fly(caller, 0, v, seconds + 1f);
            RuneMarks.Flare(b.Pickup, Futhark.Laguz);
            if (Config.Debug) Core.Log.Msg($"{caller.UserInfo.Username} pulls on the spear in {creature.SafeName}: too big to move, so they leap {distance:F1} m to it.");
            return true;
        }
        b.HarpoonBy = caller;
        b.HarpoonHand = hand;
        b.HarpoonUntil = Time.time + HarpoonMostSeconds;
        b.Tether = Runeforged.Haul.Tether(b, caller.PlayerController?.Entity);
        RuneMarks.Flare(b.Pickup, Futhark.Laguz);
        if (Config.Debug) Core.Log.Msg($"{caller.UserInfo.Username} harpoons {creature.SafeName} in.");
        return true;
    }

    // Dragging the creature in. Near enough (or stopped), the spear comes out and on to the hand.
    private static void Haul(Bound b)
    {
        var caller = b.HarpoonBy;
        var pc = caller?.PlayerController;
        var creature = b.StandOn;
        bool over = pc == null || !pc.IsAlive || !Recall.Playing(caller) || creature == null || !b.Resting || Time.time > b.HarpoonUntil
            || b.HarpoonHand == null || b.HarpoonHand.Interactor.IsInteracting;
        if (!over)
        {
            var root = Stun.AgentOf(creature) is { } agent && agent.Rigidbody != null ? agent.Rigidbody.transform : creature.transform;
            var way = Flat(pc.PlayerFeetPosition - root.position);
            if (way.magnitude <= HarpoonNear) over = true;
            else if (!Knockback.Drag(root, way.normalized, Mathf.Min(Config.HarpoonSpeed * Time.fixedDeltaTime, way.magnitude - HarpoonNear))) over = true;
        }
        if (!over) return;
        var hand = b.HarpoonHand;
        Runeforged.Haul.Untether(b);
        b.HarpoonBy = null;
        b.HarpoonHand = null;
        Drop.Unstand(b);
        if (caller != null && hand != null && pc != null && pc.IsAlive && !hand.Interactor.IsInteracting) Flight.Recall(b, caller, hand);
    }

    public static void Fly(Player who, uint entity, Vector3 v, float seconds) =>
        Wire.Send(who, WireKind.Fly, entity, true, string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F2},{3:F2},{4:F2}",
            v.x, v.y, v.z, Gravity, seconds));

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
}
