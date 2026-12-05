using HarmonyLib;
using Il2Cpp;
using Il2CppFishNet.Serializing;
using NullServers.Customization;
using AntiCheat = NullServers.Server.AntiCheat;

namespace NullServers.Patches;

[HarmonyPatch(typeof(SyncCustomization), nameof(SyncCustomization.Start))]
internal static class SyncCustomizationStartPatch
{
    public static void Postfix(SyncCustomization __instance) => UnusedHats.RepairVisuals(__instance.HatRoot);
}

[HarmonyPatch(typeof(SyncCustomization), nameof(SyncCustomization.DIAEEAFPFEP))]
internal static class SyncCustomizationNativeAppearancePatch
{
    public static bool Prefix(SyncCustomization __instance) => LiveAppearance.BeforeNativeAppearance(__instance);
}

[HarmonyPatch(typeof(SyncCustomization), nameof(SyncCustomization.JMJNPMJKFDN))]
internal static class SyncCustomizationReadAppearancePatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(PooledReader __0) => AntiCheat.CheckAppearance(__0);
}
