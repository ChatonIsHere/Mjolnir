using System.Collections.Generic;
using Alta.Networking;
using Alta.Woodcutting;
using UnityEngine;

namespace Runeforged;

// A thrown axe and trees. With Feller, it fells the standing trees in its path: the trunk is chopped through on the far
// side, so it falls the way the axe was going. With Splitter, a felled tree it hits splits at the joint nearest the hit,
// and one that's a single piece breaks up into wood, as chopping it would. Either way it flies on, a little slower, up
// to Most trees a throw. With Timber, a tree it fells hurts the creatures it comes down on.
internal static class Clearcut
{
    private const int Most = 3;
    // Thrown at least this fast (m/s) to cut through; it keeps this share of its speed after each tree.
    private const float LeastSpeed = 6f, Keep = 0.85f;
    // After cutting one, the wood it just cut doesn't stop it for this long (s).
    private const float PassSeconds = 0.6f;

    // True if the axe cut (or is passing through) a tree and should fly on.
    public static bool Try(Bound b, Collision collision)
    {
        if (!b.IsAxe || b.Mode is not (Mode.Thrown or Mode.Homing) || collision.collider == null) return false;
        var model = collision.collider.GetComponentInParent<WoodcutTreeModel>();
        if (model?.Tree == null || model.Tree.Rigidbody == null) return false;
        var v = b.LastVelocity;
        if (Time.time < b.CutUntil)
        {
            if (v.sqrMagnitude > 0.01f) b.Body.velocity = v;
            return true;
        }
        if (b.Felled >= Most || v.magnitude < LeastSpeed) return false;
        bool standing = model.Tree.Rigidbody.isKinematic;
        string did = standing ? (b.ThrowerHas(Skills.Feller) ? Fell(b, model, v) : null)
            : b.ThrowerHas(Skills.Splitter) ? Split(b, model, collision.GetContact(0).point, v) : null;
        if (did == null) return false;
        RuneMarks.Flare(b.Pickup, Futhark.Jera);
        b.Felled++;
        b.CutUntil = Time.time + PassSeconds;
        b.LastVelocity = v * Keep;
        b.Body.velocity = b.LastVelocity;
        // Charged (Storm Edge), it crackles through every tree it fells.
        if (b.Overcharged) Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s axe {did} ({b.Felled} this throw).");
        return true;
    }

    // The trunk's lowest segment above the stump (from whatever was hit: a twig, a branch, the trunk higher up), chopped
    // on the far side, so the whole tree comes down. What it did, or null.
    private static string Fell(Bound b, WoodcutTreeModel model, Vector3 v)
    {
        var stump = model;
        while (stump?.MapNode?.Parent?.Model != null) stump = stump.MapNode.Parent.Model;
        var cut = stump != null ? Above(stump) : null;
        if (cut == null || cut.FinishedDirection >= 0 || cut.Tree == null || cut.Tree.Rigidbody == null || !cut.Tree.Rigidbody.isKinematic) return null;
        int side = FarSide(cut, v);
        if (side < 0) return null;
        Core.Guard("fell", () => cut.Chop(side));
        // Chopped, the segment and all above it are a falling tree of their own.
        if (b.ThrowerHas(Skills.Timber))
        {
            bool falling = cut.Tree != null && cut.Tree.Rigidbody != null && !cut.Tree.Rigidbody.isKinematic;
            if (falling) Timber.Watch(cut.Tree, b);
            if (Config.Debug) Core.Log.Msg($"Timber: {(falling ? $"watching the falling {cut.Tree.Entity?.SafeName}" : "the chopped part isn't falling yet")}.");
        }
        return $"felled a {cut.Tree?.Species?.name ?? "tree"}";
    }

    // A felled tree: split at the joint nearest the hit, or broken up into wood if it's one piece.
    private static string Split(Bound b, WoodcutTreeModel model, Vector3 at, Vector3 v)
    {
        var tree = model.Tree;
        var cut = Nearest(tree, at);
        if (cut != null)
        {
            int side = FarSide(cut, v);
            if (side < 0 || cut.FinishedDirection >= 0) return null;
            Core.Guard("split", () => cut.Chop(side));
            return "split a felled tree";
        }
        var health = tree.GetComponentInChildren<HealthObject>();
        if (health == null || !health.enabled || health.Health <= 0f || b.Tool == null) return null;
        var hit = new Alta.Impact.ImpactHitWithTool(b.Tool, Alta.Impact.ImpactType.Slash, null, default, health.Health + 1f, 0f, 1f, 1f);
        Core.Guard("split", () => health.ReceiveDamage(health.Health + 1f, 0f, hit));
        return "broke a log up";
    }

    // The segment of a felled tree whose joint (its bottom) is nearest the point: one that has a segment below it.
    private static WoodcutTreeModel Nearest(WoodcutTree tree, Vector3 at)
    {
        WoodcutTreeModel best = null;
        float nearest = float.MaxValue;
        foreach (var m in tree.GetComponentsInChildren<WoodcutTreeModel>())
        {
            if (m?.MapNode?.Parent == null || m.FinishedDirection >= 0 || m.Tree != tree) continue;
            float d = (m.transform.position - at).sqrMagnitude;
            if (d >= nearest) continue;
            nearest = d;
            best = m;
        }
        return best;
    }

    // What stands on the stump: its heaviest piece (the trunk, not a twig).
    private static WoodcutTreeModel Above(WoodcutTreeModel stump)
    {
        if (stump.MapNode?.Children == null) return null;
        WoodcutTreeModel best = null;
        foreach (var child in stump.MapNode.Children.Values)
            if (child?.Model != null && (best == null || child.Model.Mass > best.Mass)) best = child.Model;
        return best;
    }

    // The bottom cut point facing most the way the axe travels: chopped there, the trunk falls that way.
    private static int FarSide(WoodcutTreeModel model, Vector3 travel)
    {
        var flat = Vector3.ProjectOnPlane(travel, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f) flat = travel;
        flat.Normalize();
        var points = model.WoodcutPoints;
        int best = -1;
        float most = float.MinValue;
        foreach (var p in model.BottomPoints)
        {
            float d = Vector3.Dot(model.transform.TransformDirection(p.Position).normalized, flat);
            if (d <= most) continue;
            most = d;
            best = points.IndexOf(p);
        }
        return best;
    }
}

// Timber: a tree felled by a throw, watched while it comes down. Each creature it falls on (fast enough) is hit once,
// harder the faster it was falling, and stunned.
internal static class Timber
{
    private sealed class Falling
    {
        public WoodcutTree Tree;
        public Rigidbody Body;
        public Alta.Impact.ImpactTool Tool;
        public float Since, Until;
        public readonly HashSet<uint> Hit = new();
    }

    // Watched this long (s), looking this often (s); falling slower than LeastSpeed (m/s) at its fastest point, it hurts no one.
    // A just-cut piece may get its moving body a moment later: it's given Grace (s) before a missing or still one ends it.
    private const float WatchSeconds = 8f, LookEvery = 0.05f, LeastSpeed = 3f, Grace = 0.5f;
    private static readonly List<Falling> Trees = new();
    private static float _next;

    public static int Count => Trees.Count;

    public static void Watch(WoodcutTree tree, Bound b)
    {
        if (b.Tool == null) return;
        Trees.Add(new Falling { Tree = tree, Body = tree.Rigidbody, Tool = b.Tool, Since = Time.time, Until = Time.time + WatchSeconds });
    }

    public static void Tick()
    {
        if (Trees.Count == 0 || Time.time < _next) return;
        float now = Time.time;
        _next = now + LookEvery;
        for (int i = Trees.Count - 1; i >= 0; i--)
        {
            var f = Trees[i];
            if (f.Tree != null && f.Body == null) f.Body = f.Tree.Rigidbody;
            bool still = f.Body == null || f.Body.isKinematic;
            if (f.Tree == null || f.Tool == null || now > f.Until || (still && now - f.Since > Grace))
            {
                if (Config.Debug) Core.Log.Msg($"Timber: done watching a falling tree ({f.Hit.Count} hit).");
                Trees.RemoveAt(i);
                continue;
            }
            if (still) continue;
            Core.Guard("timber", () => Look(f));
        }
    }

    // Each segment's box, a little grown: a creature whose middle is in one, while that part is moving fast, is hit.
    private static void Look(Falling f)
    {
        foreach (var m in f.Tree.GetComponentsInChildren<WoodcutTreeModel>())
        {
            if (m == null) continue;
            var box = Bounds(m);
            if (box.size == Vector3.zero) continue;
            float speed = f.Body.GetPointVelocity(box.center).magnitude;
            if (speed < LeastSpeed) continue;
            box.Expand(0.4f);
            foreach (var creature in Targets.Near(box.center, box.extents.magnitude, box.extents.y + 1f))
            {
                if (creature == null || f.Hit.Contains(creature.Identifier) || !box.Contains(Targets.AimAt(creature))) continue;
                var health = creature.GetComponentInChildren<HealthObject>();
                if (health == null || health.Health <= 0f || health is PlayerHealth) continue;
                f.Hit.Add(creature.Identifier);
                float damage = Config.TimberDamage * Mathf.Clamp(speed / 8f, 0.4f, 1.5f);
                health.DetectImpact(new Alta.Impact.ImpactHitWithTool(f.Tool, Alta.Impact.ImpactType.Blunt, null, default, damage, damage, 1f, 1f));
                Stun.Hit(creature, Config.StunSeconds);
                if (Config.Debug) Core.Log.Msg($"A felled {f.Tree.Species?.name ?? "tree"} came down on {creature.SafeName} at {speed:F1} m/s: {damage:F2} before armour.");
            }
        }
    }

    private static Bounds Bounds(WoodcutTreeModel m)
    {
        bool any = false;
        var box = new Bounds();
        foreach (var c in m.GetComponentsInChildren<Collider>())
        {
            if (c == null || c.isTrigger || !c.enabled) continue;
            if (any) box.Encapsulate(c.bounds);
            else box = c.bounds;
            any = true;
        }
        return box;
    }

}

// Woodsman's Call: calling an axe back drags the felled tree lying nearest it (within Reach) along behind it, until it's
// near the caller. Let go of if the axe jumps, or the call ends.
internal static class Haul
{
    private const float Reach = 3f, Behind = 1.5f, LetGo = 3f, MostSpeed = 12f, Acceleration = 30f, Pull = 4f;
    private static readonly Collider[] Found = new Collider[32];

    public static void Start(Bound b)
    {
        b.Log = null;
        if (!b.IsAxe || !b.ThrowerHas(Skills.WoodsmansCall)) return;
        var at = b.Body.position;
        int n = Physics.OverlapSphereNonAlloc(at, Reach, Found, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            var tree = c != null ? c.GetComponentInParent<WoodcutTree>() : null;
            if (tree == null || tree.Rigidbody == null || tree.Rigidbody.isKinematic) continue;
            float d = (c.ClosestPoint(at) - at).sqrMagnitude;
            if (d >= nearest) continue;
            nearest = d;
            b.Log = tree.Rigidbody;
        }
        if (b.Log == null) return;
        RuneMarks.Flare(b.Pickup, Futhark.Laguz);
        b.Tether = Tether(b, b.Log.GetComponentInParent<Alta.Networking.NetworkEntity>());
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s axe drags a felled tree home ({b.Log.mass:F0} kg).");
    }

    // A line from the weapon to what it drags, for as long as it does (Harpoon, Woodsman's Call).
    public static uint Tether(Bound b, Alta.Networking.NetworkEntity other)
    {
        Untether(b);
        if (other == null || b.Entity == null) return 0;
        return Runeworks.Fx.Play("tether", b.Body.position, new Runeworks.FxOptions
        {
            FollowEntity = b.Entity.Identifier, Pattern = other.Identifier.ToString(System.Globalization.CultureInfo.InvariantCulture), Duration = 8f,
        });
    }

    public static void Untether(Bound b)
    {
        if (b.Tether == 0) return;
        Runeworks.Fx.Stop(b.Tether);
        b.Tether = 0;
    }

    // Each step of the call: the tree follows a little behind the axe.
    public static void Drag(Bound b, Vector3 hand, float dt)
    {
        var log = b.Log;
        if (log == null || log.isKinematic)
        {
            b.Log = null;
            Untether(b);
            return;
        }
        var from = log.worldCenterOfMass;
        if ((from - hand).sqrMagnitude < LetGo * LetGo)
        {
            if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s axe brought a felled tree home.");
            b.Log = null;
            Untether(b);
            return;
        }
        var axe = b.Body.position;
        var v = b.Body.velocity;
        var back = v.sqrMagnitude > 0.01f ? -v.normalized : (from - axe).normalized;
        var want = Vector3.ClampMagnitude((axe + back * Behind - from) * Pull, MostSpeed);
        log.velocity = Vector3.MoveTowards(log.velocity, want, Acceleration * dt);
        log.WakeUp();
    }
}
