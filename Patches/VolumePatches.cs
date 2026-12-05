using HarmonyLib;
using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Serializing;
using NullServers.Sandbox;
using NullServers.Server;
using NullServers.UI;
using AntiCheat = NullServers.Server.AntiCheat;

namespace NullServers.Patches;

[HarmonyPatch(typeof(Volume), nameof(Volume.OnStartServer))]
internal static class VolumeOnStartServerPatch
{
    public static bool Prefix(Volume __instance) => HostTools.BeforeConsoleStart(__instance);
}

[HarmonyPatch(typeof(Volume), nameof(Volume.MFBIDLNFGPN))]
internal static class VolumeConsoleRequestPatch
{
    public static void Prefix(
        Volume __instance,
        NetworkConnection __2,
        out int __state) => SandboxWorld.BeforeConsoleRequest(__instance, __2, out __state);

    public static Exception Finalizer(
        Volume __instance,
        int __state,
        Exception __exception) => SandboxWorld.AfterConsoleRequest(__instance, __state, __exception);
}

[HarmonyPatch(typeof(Volume), nameof(Volume.OAODNHEPPPP))]
internal static class VolumeCreateCatagoryButtonsPatch
{
    public static void Prefix(Volume __instance) => SandboxMenu.BeforeCategories(__instance);

    public static void Postfix(Volume __instance) => SandboxMenu.AfterCategories(__instance);
}

[HarmonyPatch(typeof(Volume), nameof(Volume.GFJIFNPOHNA))]
internal static class VolumeSpawnAiPatch
{
    public static bool Prefix(
        Volume __instance,
        string __0,
        UnityEngine.Vector3 __1,
        UnityEngine.Quaternion __2,
        int __3,
        int __4) =>
        CollectAi.BeforeSpawn(__instance, __0, __1, __2, __3, __4);
}

[HarmonyPatch(typeof(CustardBot), nameof(CustardBot.Update))]
internal static class CollectAiUpdatePatch
{
    public static void Postfix(CustardBot __instance) => NpcSettings.AfterCollectUpdate(__instance);
}

[HarmonyPatch(typeof(CustardBot), nameof(CustardBot.KLGEJKMKFJB))]
internal static class CollectAiSearchPatch
{
    public static void Prefix(
        CustardBot __instance,
        ref string __1) => NpcSettings.BeforeCollectSearch(__instance, ref __1);
}

[HarmonyPatch(typeof(Volume), nameof(Volume.DestroyAll))]
internal static class VolumeDestroyAiPatch
{
    public static void Postfix(Volume __instance, bool __0) => CollectAi.AfterDestroyAll(__instance, __0);
}

[HarmonyPatch(typeof(Volume), nameof(Volume.Update))]
internal static class VolumeUpdatePatch
{
    public static void Prefix(Volume __instance) => SandboxMenu.BeforeNativeUpdate(__instance);

    public static void Postfix(Volume __instance) => SandboxMenu.AfterNativeUpdate(__instance);
}

[HarmonyPatch(typeof(Volume), nameof(Volume.GOLMOIGIIJB))]
internal static class VolumeOptionPatch
{
    public static bool Prefix(Volume __instance, int __0, int __1) => SandboxMenu.BeforeOption(__instance, __0, __1);
}

[HarmonyPatch(typeof(Volume), nameof(Volume.MFBIDLNFGPN))]
internal static class VolumeReadSpawnPatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(PooledReader __0) => AntiCheat.CheckSpawn(__0);
}
