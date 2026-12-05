namespace NullServers.Network;

internal static class RelaySource
{
    internal static bool AllowsGameData(bool inRoom, bool host, int route, int localPlayer = -1) =>
        inRoom && (host ? route >= 0 : route is -1 or 0 || localPlayer > 0 && route == localPlayer);
}
