using HarmonyLib;
using NullServers.Additional;
using UnityEngine;

namespace NullServers.Patches;

[HarmonyPatch(typeof(Application), nameof(Application.targetFrameRate), MethodType.Setter)]
internal static class ApplicationFrameRatePatch
{
    [HarmonyPriority(Priority.Last)]
    public static void Prefix(ref int __0) => FrameRateControl.Target(ref __0);
}

[HarmonyPatch(typeof(QualitySettings), nameof(QualitySettings.vSyncCount), MethodType.Setter)]
internal static class QualitySettingsVSyncPatch
{
    [HarmonyPriority(Priority.Last)]
    public static void Prefix(ref int __0) => FrameRateControl.VSync(ref __0);
}
