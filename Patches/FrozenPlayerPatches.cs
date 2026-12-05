using HarmonyLib;
using Il2Cpp;
using NullServers.Sandbox;
using UnityEngine;

namespace NullServers.Patches;

[HarmonyPatch(typeof(PlayerNetworkController), nameof(PlayerNetworkController.NHPMPJDNCHG))]
internal static class FrozenPlayerStatePatch
{
    [HarmonyPriority(Priority.First)]
    public static void Prefix(
        PlayerNetworkController __instance,
        ref Vector3 __0) => SandboxWorld.ClampFrozenPlayerState(__instance, ref __0);
}

[HarmonyPatch(typeof(PlayerMonster), nameof(PlayerMonster.FKOHDDHNCIN))]
internal static class FrozenMonsterStatePatch
{
    [HarmonyPriority(Priority.First)]
    public static void Prefix(
        PlayerMonster __instance,
        ref Vector3 __0) => SandboxWorld.ClampFrozenMonsterState(__instance, ref __0);
}

[HarmonyPatch(typeof(PlayerMonster), nameof(PlayerMonster.LateUpdate))]
internal static class FrozenMonsterUpdatePatch
{
    public static void Postfix(PlayerMonster __instance) => SandboxWorld.AfterFrozenMonsterUpdate(__instance);
}
