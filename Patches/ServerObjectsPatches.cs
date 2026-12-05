using HarmonyLib;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing.Server;
using Il2CppFishNet.Object;
using Il2CppFishNet.Observing;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;
using NullServers.Server;

namespace NullServers.Patches;

[HarmonyPatch(typeof(NetworkObject), nameof(NetworkObject.RebuildObservers))]
internal static class StockRoomRebuildObserversPatch
{
    public static bool Prefix(NetworkObject __instance, NetworkConnection connection, ref ObserverStateChange __result)
    {
        if (!ServerControl.HoldStockRoomObserver(__instance, connection))
        {
            return true;
        }

        __result = ObserverStateChange.Unchanged;
        return false;
    }
}

[HarmonyPatch(typeof(ServerObjects), nameof(ServerObjects.ParseServerRpc))]
internal static class ServerObjectsParseServerRpcPatch
{
    [HarmonyPriority(Priority.First)]
    public static bool Prefix(
        PooledReader reader,
        NetworkConnection conn,
        Channel channel,
        out AntiCheat.Frame __state) => AntiCheat.BeforeRpc(reader, conn, channel, out __state);

    [HarmonyPriority(Priority.First)]
    public static Exception Finalizer(
        Exception __exception,
        AntiCheat.Frame __state) => AntiCheat.AfterPacket(__exception, __state);
}
