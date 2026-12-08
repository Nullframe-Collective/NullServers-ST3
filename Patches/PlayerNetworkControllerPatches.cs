using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using Il2CppFishNet.Serializing;
using NullServers.Players;
using NullServers.Sandbox;
using UnityEngine;
using AntiCheat = NullServers.Server.AntiCheat;

namespace NullServers.Patches;

[HarmonyPatch(typeof(PlayerNetworkController), nameof(PlayerNetworkController.Awake))]
internal static class PlayerNetworkControllerAwakePatch
{
    public static bool Prefix(PlayerNetworkController __instance) => PlayerInitialization.BeforeAwake(__instance);
}

[HarmonyPatch(typeof(PlayerNetworkController), nameof(PlayerNetworkController.Update))]
internal static class PlayerNetworkControllerUpdatePatch
{
    public static bool Prefix(PlayerNetworkController __instance) => PlayerInitialization.BeforeUpdate(__instance);

    public static void Postfix(PlayerNetworkController __instance) => SandboxWorld.AfterFrozenPlayerUpdate(__instance);

    public static Exception Finalizer(PlayerNetworkController __instance, Exception __exception) =>
        PlayerUpdateGuard.Handle(__instance, __exception);
}

[HarmonyPatch(typeof(PlayerNetworkController), nameof(PlayerNetworkController.BHOBIACCHED))]
internal static class PlayerNetworkControllerReadStatePatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(PooledReader __0) => AntiCheat.CheckPlayerState(__0);
}

[HarmonyPatch]
internal static class PlayerNetworkControllerReadStringFloatPatch
{
    public static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(PlayerNetworkController), nameof(PlayerNetworkController.CMEBNPMEGFK));
        yield return AccessTools.Method(typeof(PlayerNetworkController), nameof(PlayerNetworkController.PPBAPLGCBPI));
        yield return AccessTools.Method(typeof(PlayerNetworkController), nameof(PlayerNetworkController.LPJKEKBGLHI));
    }

    [HarmonyPriority(Priority.First)]
    public static bool Prefix(PooledReader __0) => AntiCheat.CheckStringFloat(__0);
}
