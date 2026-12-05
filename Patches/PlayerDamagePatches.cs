using System.Globalization;
using HarmonyLib;
using Il2Cpp;
using NullServers.Customization;
using NullServers.Sandbox;
using UnityEngine.UI;

namespace NullServers.Patches;

[HarmonyPatch(typeof(PlayerDamage), nameof(PlayerDamage.IFMHHCIJGBP))]
internal static class PlayerDamageDeathForRagdollSyncPatch
{
    [HarmonyPriority(Priority.HigherThanNormal)]
    public static void Prefix(
        PlayerDamage __instance,
        out (int Player, RagdollSkin Skin) __state) => RagdollSync.BeforeDeath(__instance, out __state);

    [HarmonyPriority(Priority.HigherThanNormal)]
    public static Exception Finalizer(
        PlayerDamage __instance,
        Exception __exception,
        (int Player, RagdollSkin Skin) __state) => RagdollSync.AfterDeath(__instance, __exception, __state);
}

[HarmonyPatch(typeof(PlayerDamage), nameof(PlayerDamage.IFMHHCIJGBP))]
internal static class PlayerDamageDamageForSandboxWorldPatch
{
    [HarmonyPriority(Priority.Normal)]
    public static bool Prefix(PlayerDamage __instance, float __0) => SandboxWorld.BeforeDamage(__instance, __0);
}

[HarmonyPatch(typeof(PlayerDamage), nameof(PlayerDamage.Update))]
internal static class PlayerHealthNameColorPatch
{
    public static void Postfix(PlayerDamage __instance) => Players.PlayerProfiles.AfterHealthUpdate(__instance);
}

[HarmonyPatch(typeof(PlayerDamage), nameof(PlayerDamage.OnGUI))]
internal static class SandboxPlayerHealthDisplayPatch
{
    public static void Postfix(PlayerDamage __instance)
    {
        if (!SandboxWorld.HasAdminHealth(__instance) || __instance.Health < int.MaxValue || !__instance.HealthBar)
        {
            return;
        }

        Text label = __instance.HealthBar.parent?.Find("Percent")?.GetComponent<Text>();
        if (label)
        {
            label.text = __instance.Health.ToString("G", CultureInfo.InvariantCulture);
        }
    }
}
