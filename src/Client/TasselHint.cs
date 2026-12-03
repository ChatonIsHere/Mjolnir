using UnityEngine;

namespace Runeforged;

// Tying a tassel on looks like crafting: holding your untasselled bound hammer in one hand and a Rope Clump in the
// other, the game's own snap line runs from the rope to the end of the handle as it comes near, with the game's joint
// glow there, yellow, and green once it's close enough (let go of the rope then and the server ties it). Only short and medium handles
// take one.
internal static class TasselHint
{
    private const float ShowMeters = 0.45f;
    private const string RopeName = "Rope Clump";
    private const uint StripsPrefab = 63204;

    private static SplineParticlesPooled _line;
    private static Transform _end;
    private static GameObject _glow;
    private static MaterialPropertyBlock _glowColour;
    private static bool _active;
    private static readonly int EmisColor = Shader.PropertyToID("_EmisColor");

    public static void Tick()
    {
        var pc = PlayerController.Current;
        if (pc == null || !Find(pc, out var hammer, out var rope)) Hide();
        else Core.Guard("tassel hint", () => Show(pc, hammer, rope));
    }

    public static void Clear() => Hide();

    // Our untasselled hammer in one hand and a Rope Clump in the other.
    private static bool Find(PlayerController pc, out Pickup hammer, out Pickup rope)
    {
        hammer = rope = null;
        foreach (var hand in new[] { pc.LeftController, pc.RightController })
        {
            if (hand?.Interactor?.InteractingWith is not Pickup held) continue;
            var top = held.CraftingPart?.GetTopLevel()?.Pickup ?? held;
            if (top.Entity == null) continue;
            if (BoundView.IsMineUnstrapped(top.Entity.Identifier)) hammer = top;
            else if (top.Entity.name.IndexOf(RopeName, System.StringComparison.OrdinalIgnoreCase) >= 0 || top.Entity.Prefab?.Hash == StripsPrefab) rope = top;
        }
        return hammer != null && rope != null;
    }

    private static void Show(PlayerController pc, Pickup hammer, Pickup rope)
    {
        var recipe = Recipes.Match(hammer);
        if (recipe == null || recipe.Handle.Length == HandleLength.Long || !Recipes.Parts(hammer, recipe, out var head, out var handle)
            || Recipes.Grip(handle) is not { } grip)
        {
            Hide();
            return;
        }
        var end = Recipes.Pommel(head, handle, grip);
        var near = Recipes.Nearest(rope.GetComponentInChildren<Collider>(), end, rope.transform.position);
        float d = Vector3.Distance(near, end);
        if (d > ShowMeters)
        {
            Hide();
            return;
        }
        var settings = Alta.Global.GlobalSettings<PickupTypeSettings>.Instance;
        bool active = d <= Recipes.TieMeters;
        var colour = active ? settings.ActiveLineColor : settings.NormalLineColor;
        if (_end == null)
        {
            _end = new GameObject("Runeforged tassel point").transform;
            _glow = Glow(hammer);
            if (_glow != null) _glow.transform.SetParent(_end, false);
        }
        _end.position = end;
        if (_line == null || _line.IsReleased)
        {
            _line = settings.LinesPoolDefinition.Get() as SplineParticlesPooled;
            _line?.Set(_end, rope.transform, pc, colour);
            _active = active;
            Tint(colour);
        }
        else if (active != _active)
        {
            _active = active;
            _line.Color = colour;
            Tint(colour);
        }
    }

    // A copy of the game's joint glow, from one of the hammer's own joints.
    private static GameObject Glow(Pickup hammer)
    {
        var point = hammer.GetComponentInChildren<Alta.Crafting.JointPoint>(true);
        if (point == null || point.Glow == null) return null;
        var copy = Object.Instantiate(point.Glow.gameObject);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        copy.SetActive(true);
        return copy;
    }

    private static void Tint(Color colour)
    {
        var r = _glow != null ? _glow.GetComponent<Renderer>() : null;
        if (r == null) return;
        _glowColour ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(_glowColour);
        // The game's own glow colour property (JointPoint.SetGlowColor).
        _glowColour.SetColor(EmisColor, colour);
        r.SetPropertyBlock(_glowColour);
    }

    private static void Hide()
    {
        if (_line != null && !_line.IsReleased) _line.Release();
        _line = null;
        if (_end != null) Object.Destroy(_end.gameObject);
        _end = null;
        _glow = null;
    }
}
