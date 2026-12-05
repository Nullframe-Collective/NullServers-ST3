using System.Buffers.Binary;

namespace NullServers.Network;

internal static class PeerPacket
{
    internal static byte[] Encode(ushort packetId, ushort messageId, uint tick, ReadOnlySpan<byte> body, int maximum)
    {
        if (body.Length == 0 || body.Length > maximum)
        {
            return Array.Empty<byte>();
        }

        List<byte> packet = new(new byte[8]);
        uint size = (uint)body.Length * 2;

        while (size >= 128)
        {
            packet.Add((byte)(size | 128));
            size >>= 7;
        }

        packet.Add((byte)size);
        packet.AddRange(body.ToArray());
        byte[] data = packet.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data, tick);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), packetId);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), messageId);
        return data;
    }

    internal static bool Matches(ReadOnlySpan<byte> data, ushort packetId, ushort messageId) => data.Length >= 8 &&
        BinaryPrimitives.ReadUInt16LittleEndian(data[4..]) == packetId &&
        BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) == messageId;

    internal static bool TryRead(ReadOnlySpan<byte> data, ushort packetId, ushort messageId, int maximum, out int start)
    {
        start = 8;
        if (!Matches(data, packetId, messageId) || data.Length > maximum + 13)
        {
            return false;
        }

        uint size = 0;

        for (int shift = 0; shift < 35 && start < data.Length; shift += 7)
        {
            byte value = data[start++];
            if (shift == 28 && value > 15)
            {
                return false;
            }

            size |= (uint)(value & 127) << shift;
            if ((value & 128) != 0)
            {
                continue;
            }

            return (size & 1) == 0 && size > 0 && size / 2 <= maximum && size / 2 == data.Length - start;
        }

        return false;
    }
}
