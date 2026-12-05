using HarmonyLib;
using Il2Cpp;
using NullServers.Players;
using NullServers.UI;

namespace NullServers.Patches;

[HarmonyPatch(typeof(DrawPlayerName), nameof(DrawPlayerName.OnGUI))]
internal static class DrawPlayerNameOnGUIPatch
{
    public static bool Prefix(DrawPlayerName __instance, out bool? __state)
    {
        __state = null;
        PlayerNameVisibility visibility = ChatPanel.Visibility(__instance.Player);
        if (visibility == PlayerNameVisibility.Hidden)
        {
            return false;
        }

        if (visibility is PlayerNameVisibility.Name or PlayerNameVisibility.Marker)
        {
            __state = __instance.EnemyMarker;
            __instance.EnemyMarker = visibility == PlayerNameVisibility.Marker;
        }

        PlayerProfiles.BeforeDrawName(__instance);
        ChatPanel.BeforeDrawName(__instance);
        return true;
    }

    public static void Finalizer(DrawPlayerName __instance, bool? __state)
    {
        PlayerProfiles.AfterDrawName();
        ChatPanel.AfterDrawName();
        if (__state is bool marker && __instance)
        {
            __instance.EnemyMarker = marker;
        }
    }
}
