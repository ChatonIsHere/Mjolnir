using Alta.Networking;
using UnityEngine;

namespace Runeforged;

internal static class Heads
{
    // The hammer head of a hammer entity here, for lightning and sounds to follow; the pickup itself if it isn't one.
    public static Transform Of(uint entity)
    {
        var pickup = NetworkSceneManager.Current?.GetEntity(entity)?.CommonPickup;
        if (pickup == null) return null;
        var recipe = Recipes.Match(pickup);
        return Recipes.Parts(pickup, recipe, out var head, out _) ? head.transform : pickup.transform;
    }
}
