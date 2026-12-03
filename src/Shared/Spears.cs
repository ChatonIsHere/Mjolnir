using System.Collections.Generic;
using Alta.Crafting;
using Alta.Networking;
using HarmonyLib;
using UnityEngine;

namespace Runeforged;

// Mundane spears snap together. The game ships spear heads with an untyped insert, so nothing takes them; at load both
// sides give the heads a spear insert and the spear shafts' end slots a spear slot type that takes it, so a spear head
// snaps on like any other part. It changes prefabs, so every client needs the mod (it's required anyway).
internal static class Spears
{
    private static readonly AccessTools.FieldRef<JointInsert, JointInsertType> InsertType =
        AccessTools.FieldRefAccess<JointInsert, JointInsertType>("type");
    private static readonly AccessTools.FieldRef<JointSlot, List<JointSlotType>> SlotTypes =
        AccessTools.FieldRefAccess<JointSlot, List<JointSlotType>>("types");

    // The shafts a spear head goes on, by name (their end slot is the one a sword blade takes).
    public static readonly string[] ShaftNames = { "Rod Long", "Rod Medium", "Handle Spear" };
    private const string EndSlot = "Slot SwordType";

    public static int Heads { get; private set; }
    public static int Shafts { get; private set; }
    private static bool _done;

    public static void Apply()
    {
        if (_done) return;
        _done = true;
        var insert = ScriptableObject.CreateInstance<JointInsertType>();
        insert.name = "Insert SpearType";
        insert.hideFlags = HideFlags.DontUnloadUnusedAsset;
        var slot = ScriptableObject.CreateInstance<JointSlotType>();
        slot.name = "Slot SpearType";
        slot.hideFlags = HideFlags.DontUnloadUnusedAsset;
        slot.AllowedInserts.Add(insert);
        foreach (var head in Recipes.Heads)
        {
            if (head.Kind != HeadKind.Spear || PrefabManager.GetPrefab(head.Prefab)?.Entity is not { } e) continue;
            foreach (var point in e.GetComponentsInChildren<JointInsert>(true))
                if (InsertType(point) == null)
                {
                    InsertType(point) = insert;
                    Heads++;
                }
        }
        foreach (var name in ShaftNames)
        {
            uint hash = Recipes.PrefabNamed(name);
            if (hash == 0 || PrefabManager.GetPrefab(hash)?.Entity is not { } e) continue;
            foreach (var point in e.GetComponentsInChildren<JointSlot>(true))
            {
                var types = SlotTypes(point);
                bool end = false;
                foreach (var t in types)
                    if (t != null && t.name == EndSlot) end = true;
                if (!end || types.Contains(slot)) continue;
                types.Add(slot);
                Shafts++;
            }
        }
        Core.Log.Msg($"Spears: {Heads} spear head insert(s) and {Shafts} shaft end slot(s) made to fit.");
    }
}
