using HarmonyLib;
using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Object;
using UnityEngine;
using AntiCheat = NullServers.Server.AntiCheat;

namespace NullServers.Patches;

[HarmonyPatch(
    typeof(MDNMJDICGBE),
    nameof(MDNMJDICGBE.NKGHAKILAOB),
    new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(NetworkConnection), typeof(NetworkConnection), typeof(float) })]
internal static class CPPBDGGKHCBSpawnPrefabPatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(
        GameObject __0,
        ref Vector3 __1,
        NetworkConnection __3,
        out AntiCheat.SpawnScope __state) => AntiCheat.BeforeSpawnPrefab(__0, ref __1, __3, out __state);

    [HarmonyPriority(Priority.First)]
    public static void Postfix(NetworkObject __result) => AntiCheat.AfterSpawned(__result);

    [HarmonyPriority(Priority.First)]
    public static void Finalizer(AntiCheat.SpawnScope __state) => AntiCheat.AfterSpawnPrefab(__state);
}
