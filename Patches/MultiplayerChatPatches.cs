using HarmonyLib;
using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Serializing;
using NullServers.Players;
using NullServers.Server;
using NullServers.UI;
using UnityEngine;
using AntiCheat = NullServers.Server.AntiCheat;

namespace NullServers.Patches;

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.OnGUI))]
internal static class MultiplayerChatOnGuiPatch
{
    public static bool Prefix(MultiplayerChat __instance, out bool __state)
    {
        bool draw = ChatPanel.BeforeNativeGui(__instance, out __state);
        ChatPanel.DrawingNativeInput = draw;
        return draw;
    }

    public static void Finalizer(MultiplayerChat __instance, bool __state)
    {
        ChatPanel.DrawingNativeInput = false;
        ChatPanel.AfterNativeGui(__instance, __state);
    }
}

[HarmonyPatch(typeof(GUI), "HandleTextFieldEventForDesktop")]
internal static class ChatTextFieldPatch
{
    public static void Prefix(int __1, TextEditor __6)
    {
        if (ChatPanel.DrawingNativeInput
            && Event.current?.type == EventType.KeyDown
            && GUIUtility.keyboardControl == __1)
        {
            ChatPanel.RepairInputCursor(__6);
        }
    }
}

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.FDFOGHJPHPC))]
internal static class MultiplayerChatChatNamePatch
{
    public static void Prefix(int __0) => PlayerProfiles.ChatSender = __0;

    public static void Finalizer() => PlayerProfiles.ChatSender = -1;
}

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.DINJDIIHLAE))]
internal static class MultiplayerChatChatMessagePatch
{
    public static bool Prefix(NetworkConnection __2) => ServerAccess.BeforeChatMessage(__2);
}

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.DINJDIIHLAE))]
internal static class MultiplayerChatRolePlayPatch
{
    public static void Prefix(ref string __0) => ChatPanel.BeforeServerMessage(ref __0);
}

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.MPEBKEEMDJF))]
internal static class MultiplayerChatAddMessagePatch
{
    public static void Prefix(ref string __0, ref string __1, out string __state)
    {
        PlayerProfiles.BeforeChatLine(ref __0);
        __state = __1;
        __1 = Network.ChatRolePlay.Plain(__1);
    }

    public static void Postfix(
        MultiplayerChat __instance,
        string __state) => ChatPanel.AfterAddMessage(__instance, __state);
}

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.BAGAEHKBOGK))]
internal static class MultiplayerChatReadMessagePatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(PooledReader __0) => AntiCheat.CheckChat(__0);
}
