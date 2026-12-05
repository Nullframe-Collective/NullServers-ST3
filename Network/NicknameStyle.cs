using System.Buffers.Binary;
using System.Text.Json;
using NullServers.Players;

namespace NullServers.Network;

internal sealed record NicknameStyle(
    int Version,
    string Color,
    NameColorMode Mode,
    string Gradient,
    float Speed,
    string[] Extra,
    bool Reverse)
{
    internal const ushort BroadcastId = 0x4E53;
    internal const int MaxBytes = 512;

    internal static NicknameStyle From(PlayerProfile profile) =>
        new(
            1,
            profile.ColorHex,
            profile.ColorMode,
            profile.GradientColor,
            profile.ColorSpeed,
            profile.ExtraColors,
            profile.Reverse);

    internal PlayerProfile Profile(string account) => PlayerProfile.Normalize(
        account,
        Color,
        Mode,
        Gradient,
        Speed,
        Extra,
        Reverse);

    internal byte[] Encode(ushort packetId, uint tick)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(this);
        if (body.Length > MaxBytes)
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
        packet.AddRange(body);
        byte[] data = packet.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data, tick);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), packetId);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), BroadcastId);
        return data;
    }

    internal static bool Matches(ReadOnlySpan<byte> data, ushort packetId) => data.Length >= 8 &&
        BinaryPrimitives.ReadUInt16LittleEndian(data[4..]) == packetId &&
        BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) == BroadcastId;

    internal static bool TryRead(ReadOnlySpan<byte> data, ushort packetId, out NicknameStyle style)
    {
        style = null;
        if (!Matches(data, packetId) || data.Length > MaxBytes + 13)
        {
            return false;
        }

        uint packed = 0;
        int start = 8;
        bool complete = false;

        for (int shift = 0; shift < 35 && start < data.Length; shift += 7)
        {
            byte value = data[start++];
            if (shift == 28 && value > 15)
            {
                return false;
            }

            packed |= (uint)(value & 127) << shift;
            if ((value & 128) != 0)
            {
                continue;
            }

            complete = true;
            break;
        }

        if (!complete || (packed & 1) != 0 || packed / 2 != data.Length - start)
        {
            return false;
        }

        try
        {
            NicknameStyle received = JsonSerializer.Deserialize<NicknameStyle>(
                data[start..],
                new JsonSerializerOptions { MaxDepth = 8 });
            if (received == null || received.Version != 1 || received.Extra?.Length > PlayerProfile.ExtraColorLimit)
            {
                return false;
            }

            PlayerProfile profile = received.Profile("Player");
            NicknameStyle normalized = From(profile);
            if (received.Color != normalized.Color || received.Mode != normalized.Mode || received.Gradient != normalized.Gradient ||
                received.Speed != normalized.Speed || !(received.Extra
                    ?? Array.Empty<string>()).SequenceEqual(normalized.Extra
                    ?? Array.Empty<string>()))
            {
                return false;
            }

            style = received;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
