namespace NullServers.Network;

internal static class PacketSplit
{
    internal static int Padding(int length, int safe, int split, bool reliable) =>
        reliable && safe > 0 && split >= safe && length > safe && length <= split ? split + 1 - length : 0;
}
