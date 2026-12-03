using HarmonyLib;
using UnityEngine;

namespace Runeforged;

// Carrying our own body (the Bifrost lift, Thor flight). A forced-locomotion move doesn't stick: walking's character
// controller ignores it and puts the body back each frame. So while carried, a walking modifier turns off walking's
// gravity and stick input, the game's infinite-fall check is skipped (high up with nothing below, it would put us back
// on the ground), and each move is a Reposition, which walking follows and which resets the fall height, so nothing
// counts as a fall. (Found by the Heimdall session, whose Lift does the same.)
internal static class Carry
{
    private static int _carriers;
    private static SmoothLocomotion _walking;
    private static readonly Modifier Hold = new();

    public static void Patch() => Core.Patch(AccessTools.Method(typeof(SmoothLocomotion), "CheckForInfiniteFall"),
        "Carry", typeof(Carry), prefix: nameof(FallCheck));

    // One carrier starts (pair each with one End).
    public static void Begin(PlayerController pc)
    {
        if (_carriers++ > 0) return;
        _walking = (pc as SmoothLocomotionPlayerController)?.SmoothLocomotion;
        _walking?.InitializeModifier(Hold);
    }

    public static void End()
    {
        if (_carriers == 0 || --_carriers > 0) return;
        _walking?.RemoveModifier(Hold);
        _walking = null;
    }

    public static void Move(PlayerController pc, Vector3 feet)
    {
        pc.LocomotionController.MoveTo(feet, LocomotionFunction.Reposition);
        pc.MarkMovedForViewComfort();
    }

    // Only while we carry (another mod skipping it for its own reasons is left to do so).
    private static bool FallCheck() => _carriers == 0;

    private sealed class Modifier : ISmoothLocomotionModifier
    {
        public bool CanOverrideMovement => true;
        public bool MovementOverride() => _carriers > 0;
        public bool IsOverridingMovement() => _carriers > 0;
        public void GetFrictionMultiplier(ref float friction) { }
        public void GetHeight(ref float height) { }
        public void GetUpwardGrip(ref float upwardGrip) { }
        public void LocomotionUpdate() { }
        public void IsBlockingTeleportation(ref bool isBlocking) { }
    }
}
