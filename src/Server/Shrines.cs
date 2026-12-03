using UnityEngine;

namespace Runeforged;

// The five skill shrines, where weapons are attuned: the game's shrine positions, and each one's rune circle.
internal sealed class Site
{
    public Shrine Shrine;
    public Vector3 Centre;
    // The Runeworks rune-circle design and colour of its attunement.
    public string Pattern;
    public Color Colour;
}

internal static class Shrines
{
    public static readonly Site[] All =
    {
        new() { Shrine = Shrine.Forging, Centre = new Vector3(-641f, 152f, 28f), Pattern = "compass", Colour = new Color(1f, 0.55f, 0.15f) },
        new() { Shrine = Shrine.Melee, Centre = new Vector3(-1400f, 177f, 169f), Pattern = "valknut", Colour = new Color(0.9f, 0.15f, 0.1f) },
        new() { Shrine = Shrine.Woodcutting, Centre = new Vector3(-413f, 164f, 19f), Pattern = "spiral", Colour = new Color(0.3f, 0.85f, 0.3f) },
        new() { Shrine = Shrine.Ranged, Centre = new Vector3(-834f, 214f, 377f), Pattern = "star8", Colour = new Color(0.6f, 0.85f, 1f) },
        new() { Shrine = Shrine.Mining, Centre = new Vector3(-822f, 181f, -54f), Pattern = "star6", Colour = new Color(1f, 0.75f, 0.2f) },
    };

    public static Site Of(Shrine shrine)
    {
        foreach (var s in All)
            if (s.Shrine == shrine) return s;
        return All[0];
    }

    // The shrine these feet are at (within ShrineRadius across and ShrineHeight up or down of its centre), or null.
    public static Site At(Vector3 feet)
    {
        float r2 = Config.ShrineRadius * Config.ShrineRadius;
        foreach (var s in All)
        {
            var d = feet - s.Centre;
            if (Mathf.Abs(d.y) <= Config.ShrineHeight && d.x * d.x + d.z * d.z <= r2) return s;
        }
        return null;
    }
}
