using Alta.Woodcutting;
using UnityEngine;

namespace Runeforged;

// Clear-cutting: a thrown Stormbreaker fells the standing trees in its path. Its trunk is chopped through on the far
// side, so it falls the way the axe was going, and the axe flies on, a little slower, up to Most trees a throw.
internal static class Clearcut
{
    private const int Most = 3;
    // Thrown at least this fast (m/s) to cut through; it keeps this share of its speed after each tree.
    private const float LeastSpeed = 6f, Keep = 0.85f;
    // After felling one, the trunk it just cut doesn't stop it for this long (s).
    private const float PassSeconds = 0.6f;

    // True if the axe cut (or is passing through) a tree and should fly on.
    public static bool Try(Bound b, Collision collision)
    {
        if (!b.Stormbreaker || b.Mode is not (Mode.Thrown or Mode.Homing) || collision.collider == null) return false;
        var model = collision.collider.GetComponentInParent<WoodcutTreeModel>();
        if (model == null) return false;
        var v = b.LastVelocity;
        if (Time.time < b.CutUntil)
        {
            if (v.sqrMagnitude > 0.01f) b.Body.velocity = v;
            return true;
        }
        if (b.Felled >= Most || v.magnitude < LeastSpeed) return false;
        // The lowest standing segment that can come off: the one hit, or the first above it if that's the stump.
        var cut = model.MapNode?.Parent != null ? model : Above(model);
        if (cut == null || cut.FinishedDirection >= 0 || cut.Tree == null || cut.Tree.Rigidbody == null || !cut.Tree.Rigidbody.isKinematic) return false;
        int side = FarSide(cut, v);
        if (side < 0) return false;
        Core.Guard("clear-cut", () => cut.Chop(side));
        b.Felled++;
        b.CutUntil = Time.time + PassSeconds;
        b.LastVelocity = v * Keep;
        b.Body.velocity = b.LastVelocity;
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s Stormbreaker felled a {cut.Tree.Species?.name ?? "tree"} ({b.Felled} this throw).");
        return true;
    }

    private static WoodcutTreeModel Above(WoodcutTreeModel stump)
    {
        if (stump.MapNode?.Children == null) return null;
        foreach (var child in stump.MapNode.Children.Values)
            if (child?.Model != null) return child.Model;
        return null;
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
