using HarmonyLib;
using Il2Cpp;
using Il2CppFishNet.Serializing;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using NullServers.Network;
using NullServers.Players;
using UnityEngine;
using AntiCheat = NullServers.Server.AntiCheat;

namespace NullServers.Patches;

[HarmonyPatch(typeof(WhoKilledWho), nameof(WhoKilledWho.ACFAGKDELIB))]
internal static class WhoKilledWhoReadNoticePatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(PooledReader __0) => AntiCheat.CheckNotification(__0);
}

[HarmonyPatch(typeof(WhoKilledWho), nameof(WhoKilledWho.GBKFJMMEGNC))]
internal static class WhoKilledWhoSendNoticeToServerPatch
{
    public static bool Prefix(WhoKilledWho __instance, string __0, string __1, string __2, string __3)
    {
        JoinNotices notices = JoinNotices.Instance;
        if (notices == null)
        {
            return true;
        }

        return notices.ShouldSendToServer(__instance, __0, __1, __2, __3);
    }
}

[HarmonyPatch(typeof(WhoKilledWho), nameof(WhoKilledWho.FHOHODGMGPL))]
internal static class WhoKilledWhoBroadcastNoticePatch
{
    public static bool Prefix(string __0, string __2)
    {
        JoinNotices notices = JoinNotices.Instance;
        if (notices == null)
        {
            return true;
        }

        return notices.ShouldBroadcast(__0, __2);
    }
}

[HarmonyPatch(typeof(WhoKilledWho), nameof(WhoKilledWho.KKMGGCFICPN))]
internal static class WhoKilledWhoNoticeNamePatch
{
    public static void Postfix(ref string __result) => PlayerProfiles.AfterNoticeName(ref __result);
}

[HarmonyPatch(typeof(WhoKilledWho), nameof(WhoKilledWho.OnGUI))]
internal static class WhoKilledWhoDrawPatch
{
    private static int _label = -1;

    public static void Prefix(out int __state)
    {
        __state = _label;
        _label = 0;
    }

    public static void Finalizer(int __state) => _label = __state;

    internal static bool NextIsName()
    {
        if (_label < 0)
        {
            return false;
        }

        bool name = _label != 1;
        _label = (_label + 1) % 3;
        return name;
    }
}

[HarmonyPatch(typeof(GUILayout), nameof(GUILayout.Label),
    new[] { typeof(string), typeof(GUIStyle), typeof(Il2CppReferenceArray<GUILayoutOption>) })]
internal static class WhoKilledWhoLabelPatch
{
    public static void Prefix(
        ref string __0,
        GUIStyle __1,
        out (bool Active, bool RichText, Color Color, Color Content) __state)
    {
        __state = default;
        if (!WhoKilledWhoDrawPatch.NextIsName() || __1 == null || PlayerProfiles.NoticeProfile(__0) is not { } notice)
        {
            return;
        }

        __0 = notice.Tag + NameColors.RichName(notice.Profile, NameColors.Now, ChatRolePlay.Escape(__0));
        __state = (true, __1.richText, GUI.color, GUI.contentColor);
        __1.richText = true;
        GUI.color = new Color(1f, 1f, 1f, __state.Color.a);
        GUI.contentColor = new Color(1f, 1f, 1f, __state.Content.a);
    }

    public static void Finalizer(GUIStyle __1, (bool Active, bool RichText, Color Color, Color Content) __state) =>
        PlayerProfiles.AfterNameLabel(__1, __state);
}
