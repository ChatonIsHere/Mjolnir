using System.Collections.Generic;
using System.Globalization;
using Alta.Networking;
using HarmonyLib;
using UnityEngine;

namespace Runeforged;

// Guided arrows (Archery.cs on the server): our game flies each arrow itself from the shot, so it turns it toward the
// same target at the same rate, after its own flight step, and the path matches the server's.
internal static class ArrowView
{
    private static readonly Dictionary<uint, (uint target, float turn)> Guided = new();

    public static void Patch()
    {
        Core.Patch(AccessTools.Method(typeof(Arrow), "ComplexArrowFlight"), "Guided arrows", typeof(ArrowView), postfix: nameof(Steer));
        Core.Patch(AccessTools.Method(typeof(Arrow), "SimpleArrowFlight"), "Guided arrows (simple)", typeof(ArrowView), postfix: nameof(Steer));
    }

    public static void Set(uint arrow, bool on, string text)
    {
        if (!on)
        {
            Guided.Remove(arrow);
            return;
        }
        var parts = (text ?? "").Split(',');
        if (parts.Length >= 2 && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint target)
            && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float turn))
            Guided[arrow] = (target, turn);
    }

    private static void Steer(Arrow __instance)
    {
        if (Guided.Count == 0 || __instance.Entity == null || !Guided.TryGetValue(__instance.Entity.Identifier, out var g)) return;
        var target = NetworkSceneManager.Current?.GetEntity(g.target);
        var body = __instance.Entity.CommonPickup?.Rigidbody;
        if (target == null || body == null) return;
        var c = ArrowSteer.BodyOf(target);
        if (!ArrowSteer.Toward(body, c != null ? c.bounds.center : target.transform.position, g.turn, Time.fixedDeltaTime))
            Guided.Remove(__instance.Entity.Identifier);
    }

    public static void Clear() => Guided.Clear();
}
