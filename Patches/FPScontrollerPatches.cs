using HarmonyLib;
using Il2Cpp;
using NullServers.Sandbox;

namespace NullServers.Patches;

[HarmonyPatch(typeof(FPScontroller), nameof(FPScontroller.Update))]
internal static class FPScontrollerUpdatePatch
{
    public static bool Prefix(FPScontroller __instance, out FPScontroller __state)
    {
        __state = SandboxApplicationQuitPatch.Movement;
        if (!SandboxWorld.BeforeMovement(__instance))
        {
            return false;
        }

        if (SandboxWorld.HasAdminSpeed(__instance))
        {
            SandboxApplicationQuitPatch.Movement = __instance;
        }

        return true;
    }

    public static void Finalizer(FPScontroller __state) => SandboxApplicationQuitPatch.Movement = __state;
}

[HarmonyPatch(typeof(FPScontroller), nameof(FPScontroller.FixedUpdate))]
internal static class FPScontrollerFixedUpdatePatch
{
    public static bool Prefix(FPScontroller __instance) => SandboxWorld.BeforeFixedMovement(__instance);
}
