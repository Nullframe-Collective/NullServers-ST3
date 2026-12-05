using System.Reflection;
using HarmonyLib;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing.Server;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;
using NullServers.Players;
using NullServers.Server;

namespace NullServers.Patches;

[HarmonyPatch(typeof(ServerManager), nameof(ServerManager.ParseBroadcast))]
internal static class ServerManagerParseBroadcastForPlayerProfilesPatch
{
    public static bool Prefix(
        ServerManager __instance,
        PooledReader reader,
        NetworkConnection conn,
        Channel channel) => PlayerProfiles.BeforeServerBroadcast(__instance, reader, conn, channel);
}

[HarmonyPatch(typeof(ServerManager), nameof(ServerManager.ParseBroadcast))]
internal static class ServerManagerParseBroadcastForAntiCheatPatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(
        PooledReader reader,
        NetworkConnection conn,
        Channel channel,
        out AntiCheat.Frame __state) =>
        AntiCheat.BeforeBroadcast(reader, conn, channel, out __state);

    [HarmonyPriority(Priority.First)]
    public static Exception Finalizer(
        Exception __exception,
        AntiCheat.Frame __state) => AntiCheat.AfterPacket(__exception, __state);
}

[HarmonyPatch]
internal static class ServerManagerKickForRelayStaffPatch
{
    public static IEnumerable<MethodBase> TargetMethods() =>
        typeof(ServerManager).GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(method => method.Name == nameof(ServerManager.Kick));

    public static bool Prefix(object[] __args) => ServerControl.AllowKick(__args.Length > 0 ? __args[0] : null);
}
