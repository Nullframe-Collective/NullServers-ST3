using System.Buffers.Binary;
using System.Globalization;
using NullServers.Players;

namespace NullServers.Network;

internal static class AppearanceStyle
{
    private const int ChannelScale = 1 << 24;
    private const int ChannelMask = (1 << 15) - 1;
    private const int FrameLimit = 8;
    private const ulong Marker = 0xB47;
    private const int HeaderSize = 5;

    internal static ulong[] Encode(NicknameStyle style)
    {
        string[] extra = style.Extra ?? Array.Empty<string>();
        int payloadSize = HeaderSize + (2 + extra.Length) * 3;
        byte[] data = new byte[(payloadSize + 4) / 3 * 3];
        data[0] = (byte)((int)style.Mode | (style.Reverse ? 8 : 0) | (extra.Length << 4));
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(1), style.Speed);
        WriteColor(data.AsSpan(5), style.Color);
        WriteColor(data.AsSpan(8), style.Gradient);
        for (int index = 0; index < extra.Length; index++)
        {
            WriteColor(data.AsSpan(11 + index * 3), extra[index]);
        }

        ushort checksum = Checksum(data.AsSpan(0, payloadSize));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(payloadSize), checksum);
        ulong[] frames = new ulong[data.Length / 3];
        for (int index = 0; index < frames.Length; index++)
        {
            int start = index * 3;
            frames[index] = data[start] | ((ulong)data[start + 1] << 8) | ((ulong)data[start + 2] << 16) |
                ((ulong)index << 24) | ((ulong)(checksum & 63) << 27) | (Marker << 33);
        }

        return frames;
    }

    internal static (float Red, float Green, float Blue) Apply(ulong frame, float red, float green, float blue) =>
        (ApplyChannel(red, (int)(frame & ChannelMask)), ApplyChannel(green, (int)((frame >> 15) & ChannelMask)),
            ApplyChannel(blue, (int)(frame >> 30)));

    internal static bool TryFrame(float red, float green, float blue, out ulong frame)
    {
        frame = 0;
        if (!TryChannel(red, out ulong first)
            || !TryChannel(green, out ulong second)
            || !TryChannel(blue, out ulong third))
        {
            return false;
        }

        frame = first | (second << 15) | (third << 30);
        return frame >> 33 == Marker;
    }

    private static int Anchor(float value) => Math.Clamp(
        (int)MathF.Round(value * 255f) * 65793 - 16384,
        0,
        ChannelScale - 32768);

    private static float ApplyChannel(
        float value,
        int part) => (Anchor(Math.Clamp(value, 0f, 1f)) + part) / (float)ChannelScale;

    private static bool TryChannel(float value, out ulong part)
    {
        part = 0;
        if (!(value >= 0f && value < 1f))
        {
            return false;
        }

        float scaled = value * ChannelScale;
        int bits = (int)scaled;
        int offset = bits - Anchor(value);
        if (bits != scaled || (uint)offset > ChannelMask)
        {
            return false;
        }

        part = (ulong)offset;
        return true;
    }

    private static void WriteColor(Span<byte> data, string color)
    {
        int rgb = int.Parse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        data[0] = (byte)(rgb >> 16);
        data[1] = (byte)(rgb >> 8);
        data[2] = (byte)rgb;
    }

    private static string ReadColor(ReadOnlySpan<byte> data) => $"#{data[0]:X2}{data[1]:X2}{data[2]:X2}";

    private static ushort Checksum(ReadOnlySpan<byte> data)
    {
        uint hash = 2166136261;
        foreach (byte value in data)
        {
            hash = unchecked((hash ^ value) * 16777619);
        }

        return (ushort)(hash ^ (hash >> 16));
    }

    internal sealed class Reader
    {
        private readonly byte[] _data = new byte[FrameLimit * 3];
        private ulong _last;
        private int _tag = -1;
        private int _mask;

        internal NicknameStyle Receive(ulong frame)
        {
            if (_last == frame)
            {
                return null;
            }

            _last = frame;
            int tag = (int)((frame >> 27) & 63);
            if (tag != _tag)
            {
                _tag = tag;
                _mask = 0;
            }

            int index = (int)((frame >> 24) & 7);
            int start = index * 3;
            _data[start] = (byte)frame;
            _data[start + 1] = (byte)(frame >> 8);
            _data[start + 2] = (byte)(frame >> 16);
            _mask |= 1 << index;
            if ((_mask & 1) == 0)
            {
                return null;
            }

            int header = _data[0];
            int extraCount = (header >> 4) & 3;
            int payloadSize = HeaderSize + (2 + extraCount) * 3;
            int required = (1 << ((payloadSize + 4) / 3)) - 1;
            if ((_mask & required) != required)
            {
                return null;
            }

            _mask = 0;
            var mode = (NameColorMode)(header & 7);
            float speed = BinaryPrimitives.ReadSingleLittleEndian(_data.AsSpan(1));
            ushort checksum = Checksum(_data.AsSpan(0, payloadSize));
            if ((header & 0xC0) != 0 || !Enum.IsDefined(typeof(NameColorMode), mode) || !(speed is >= 0.1f and <= 5f) ||
                (checksum & 63) != _tag || BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(payloadSize)) != checksum)
            {
                return null;
            }

            string[] extra = extraCount == 0 ? null : new string[extraCount];
            for (int item = 0; item < extraCount; item++)
            {
                extra[item] = ReadColor(_data.AsSpan(11 + item * 3));
            }

            return new NicknameStyle(
                1,
                ReadColor(_data.AsSpan(5)),
                mode,
                ReadColor(_data.AsSpan(8)),
                speed,
                extra,
                (header & 8) != 0);
        }
    }
}

