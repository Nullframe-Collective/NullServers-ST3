using HarmonyLib;
using Il2Cpp;
using NullServers.Sandbox;
using NullServers.UI;
using UnityEngine;

namespace NullServers.Patches;

[HarmonyPatch(typeof(WeaponScript), "Update")]
internal static class WeaponScriptUpdatePatch
{
    public static bool Prefix(Component __instance) => SandboxMenu.BeforeWeapon(__instance);
}

[HarmonyPatch(typeof(WeaponScript), nameof(WeaponScript.JDFIOOGOGNM))]
internal static class WeaponScriptFovPatch
{
    public static void Prefix(
        WeaponScript __instance,
        out float? __state) => __state = SandboxWorld.BeforeWeaponFov(__instance);

    public static void Finalizer(WeaponScript __instance, float? __state)
    {
        if (__state is float original)
        {
            __instance.HipFireFov = original;
        }
    }
}

[HarmonyPatch(typeof(WeaponScript), "Start")]
internal static class WeaponScriptStartPatch
{
    public static void Postfix(WeaponScript __instance) => SandboxWorld.AfterWeaponStart(__instance);
}
