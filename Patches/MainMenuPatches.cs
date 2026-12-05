using HarmonyLib;
using Il2Cpp;
using NullServers.UI;

namespace NullServers.Patches;

[HarmonyPatch(typeof(MainMenu), nameof(MainMenu.OnGUI))]
internal static class MainMenuOnGUIForAddonMenuPatch
{
    public static bool Prefix() => AddonMenu.BeforeMainGUI();

    public static void Postfix() => AddonMenu.AfterMainGUI();
}

[HarmonyPatch(typeof(LGNSystem), nameof(LGNSystem.Logout))]
internal static class MainMenuLogoutPatch
{
    public static void Prefix() => ServerMenu.DisconnectForLogout();
}

[HarmonyPatch(typeof(MainMenu), nameof(MainMenu.ShowLobby))]
internal static class MainMenuShowLobbyPatch
{
    public static bool Prefix(MainMenu __instance) => ServerMenu.BeforeShowLobby(__instance);

    public static void Postfix(MainMenu __instance, bool __runOriginal)
    {
        if (__runOriginal)
        {
            ServerMenu.AfterShowLobby(__instance);
        }
    }
}

[HarmonyPatch(typeof(MainMenu), nameof(MainMenu.OnGUI))]
internal static class MainMenuOnGUIForCommunityMenuPatch
{
    [HarmonyPriority(Priority.High)]
    public static bool Prefix() => CommunityMenu.BeforeGUI();
}

[HarmonyPatch(typeof(MainMenu), nameof(MainMenu.OnGUI))]
internal static class MainMenuOnGUIForDialogsPatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix() => !AccountMenu.CoversGameMenu;
}
