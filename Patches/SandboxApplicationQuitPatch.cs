using HarmonyLib;
using Il2Cpp;
using NullServers.Sandbox;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NullServers.Patches;

[HarmonyPatch(typeof(Application), nameof(Application.Quit), new System.Type[] { })]
internal static class SandboxApplicationQuitPatch
{
    [ThreadStatic]
    internal static FPScontroller Movement;

    [ThreadStatic]
    internal static PlayerDamage Damage;

    public static bool Prefix() => SceneManager.GetActiveScene().name == "MainMenu" ||
        !(Movement && Movement.Movement is { maxForwardSpeedNow: > 15f } || Damage && Damage.Health > 150f);
}

[HarmonyPatch(typeof(PlayerDamage), nameof(PlayerDamage.Update))]
internal static class SandboxHealthQuitScopePatch
{
    public static void Prefix(PlayerDamage __instance, out PlayerDamage __state)
    {
        __state = SandboxApplicationQuitPatch.Damage;
        if (SandboxWorld.HasAdminHealth(__instance))
        {
            SandboxApplicationQuitPatch.Damage = __instance;
        }
    }

    public static void Finalizer(PlayerDamage __state) => SandboxApplicationQuitPatch.Damage = __state;
}

