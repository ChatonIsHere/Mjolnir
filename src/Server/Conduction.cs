using Alta.Networking;
using UnityEngine;

namespace Runeforged;

// Conduction: Thor's lightning carries through water and metal. Whatever stands in water, is out under open sky in
// falling rain or snow (TownRain), or is a player holding metal conducts: a chain leaps further on from it, and it
// takes more from a chain, a blast or the stream.
internal static class Conduction
{
    // How much further a chain leaps from a conductor, and how much more a conductor takes.
    public const float ReachX = 1.6f, DamageX = 1.3f;
    // Rain counts from this storm strength up (0-1).
    private const float RainFrom = 0.3f;
    private static readonly Collider[] Found = new Collider[4];
    private static int _water = -2;

    public static float Damage(NetworkEntity root, Vector3 at) => Conducts(root, at, out _) ? DamageX : 1f;

    public static float Reach(NetworkEntity root, Vector3 at) => Conducts(root, at, out _) ? ReachX : 1f;

    public static bool Conducts(NetworkEntity root, Vector3 at, out string why)
    {
        why = null;
        if (root == null) return false;
        if (_water == -2) _water = LayerMask.NameToLayer("Water");
        var feet = root.transform.position + Vector3.up * 0.2f;
        if (_water >= 0)
        {
            int n = Physics.OverlapSphereNonAlloc(feet, 0.4f, Found, 1 << _water, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++) Found[i] = null;
            if (n > 0)
            {
                why = "in water";
                return true;
            }
        }
        if (Storm.Strength >= RainFrom && Sky.Open(Storm.Above(root, at)))
        {
            why = "out in the storm";
            return true;
        }
        var pc = root.GetComponentInChildren<PlayerController>();
        if (pc != null && (HoldsMetal(pc.LeftController) || HoldsMetal(pc.RightController)))
        {
            why = "holding metal";
            return true;
        }
        return false;
    }

    private static bool HoldsMetal(Controller c)
    {
        if (c?.Interactor?.InteractingWith is not Pickup p) return false;
        var top = p.CraftingPart?.GetTopLevel()?.Pickup ?? p;
        foreach (var part in top.GetComponentsInChildren<PhysicalMaterialPart>())
            if (Metals.IsMetal(part.PhysicalMaterial?.name)) return true;
        return false;
    }
}
