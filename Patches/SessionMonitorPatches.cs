using HarmonyLib;
using Il2Cpp;
using NullServers.Game;

namespace NullServers.Patches;

[HarmonyPatch(typeof(SessionMonitor), nameof(SessionMonitor.BBPPMAIECAA))]
internal static class SessionMonitorSpeedReportPatch
{
    public static bool Prefix(float __0) => !MovementAllowance.Covers(__0);
}
