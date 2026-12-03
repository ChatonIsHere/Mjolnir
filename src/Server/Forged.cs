using Alta.Blacksmithing;
using UnityEngine;

namespace Runeforged;

// Finishing forged parts (a spear head) the server made itself: an unfinished forged part won't join anything.
// Known issue: a spear head spawned and finished by the server shows no blade on clients (its mesh stays empty there),
// though it's whole on the server. Re-sending the finish and the forged points a second later didn't change that.
internal static class Forged
{
    public static void Finish(Component part)
    {
        if (part == null) return;
        foreach (var model in part.GetComponentsInChildren<ForgedModel>())
            if (!model.IsDone) model.ForceComplete(isPlayingEffects: false);
    }
}
