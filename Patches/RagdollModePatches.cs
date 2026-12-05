using HarmonyLib;
using Il2Cpp;
using NullServers.Customization;
using NullServers.Sandbox;

namespace NullServers.Patches;

[HarmonyPatch(typeof(RagdollMode), nameof(RagdollMode.OnEnable))]
internal static class RagdollModeOnEnablePatch
{
    public static bool Prefix(RagdollMode __instance, out RagdollSkin __state)
    {
        __state = RagdollSync.NativeSkin(__instance);
        return RagdollSync.BeforeEnable(__instance);
    }

    public static void Postfix(RagdollMode __instance, RagdollSkin __state, bool __runOriginal)
    {
        if (__runOriginal && __state != null)
        {
            RagdollSync.AfterNativeEnable(__instance, __state);
        }
    }
}
