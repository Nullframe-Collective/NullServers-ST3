using HarmonyLib;
using Il2Cpp;
using NullServers.Server;

namespace NullServers.Patches;

[HarmonyPatch(typeof(MapViewSettings), nameof(MapViewSettings.DCPMBILJFGL))]
internal static class MapViewSettingsMapViewRestoredPatch
{
    public static void Postfix() => ServerControl.AfterMapViewRestored();
}
