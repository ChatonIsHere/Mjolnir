using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;

namespace Runeforged;

// Who is an admin: a player with one of Config.AdminRoles in TavernLib's users.json, read by reflection so Mjolnir
// doesn't need TavernLib. Without TavernLib nobody is.
internal static class Access
{
    private static MethodInfo _getRoles;
    private static bool _looked;

    public static bool IsAdmin(Player player)
    {
        var name = player?.UserInfo?.Username;
        if (string.IsNullOrEmpty(name)) return false;
        if (!_looked)
        {
            _looked = true;
            _getRoles = AccessTools.TypeByName("TavernLib.ModdingApi.Roles")?.GetMethod("GetRoles", new[] { typeof(string) });
            if (_getRoles == null) Core.Log.Warning("TavernLib's Roles not found: nobody is a Runeforged admin.");
        }
        if (_getRoles == null) return false;
        try
        {
            if (_getRoles.Invoke(null, new object[] { name }) is not IEnumerable roles) return false;
            var admin = Config.AdminRoles;
            foreach (var r in roles)
                foreach (var a in admin)
                    if (string.Equals(a, r as string, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        catch (Exception e)
        {
            Core.Log.Warning($"Reading {name}'s roles failed: {e.InnerException?.Message ?? e.Message}");
            return false;
        }
    }
}
