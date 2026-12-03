using System.Collections.Generic;
using Alta.Utilities;
using UnityEngine;

namespace Runeforged;

// Sounds, through the game's own audio (Wwise: the game ships with Unity's audio switched off, so nothing else is
// heard). For now the game's own sound effects stand in; Runeforged's own sounds would come in a Wwise bank of their own
// (Wwise 2019.2, the game's bank version 135), played the same way.
internal static class Sounds
{
    private static readonly HashSet<SoundEffect> Missing = new();
    private static bool _off;

    // A one-shot at a point, on behalf of that object (the game uses it to skip repeats in the same frame). A headless
    // game (a rover) drops its sound table, so there it's off; anything else going wrong turns it off once, said once.
    public static void At(SoundEffect effect, Vector3 at, GameObject caller)
    {
        if (_off || caller == null) return;
        if (ApplicationManager.IsHeadless)
        {
            _off = true;
            return;
        }
        try
        {
            var audio = SingletonBehaviour<AudioManager>.Instance;
            if (audio == null || audio.IsMuted) return;
            var set = audio.Resolve(null, effect, caller);
            if (set == null)
            {
                if (Missing.Add(effect)) Core.Log.Warning($"The game has no sound for {effect}.");
                return;
            }
            audio.PlaySoundEffectAt(set, at, caller);
        }
        catch (System.Exception e)
        {
            _off = true;
            Core.Log.Warning($"Sounds are off: playing {effect} failed ({e.Message}).");
        }
    }
}
