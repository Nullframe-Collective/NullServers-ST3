using System.Buffers.Binary;
using System.Text;

namespace NullServers.Network;

internal enum WeaponEvent
{
    None,
    Automatic,
    Shotgun,
    Launcher,
    Melee
}

internal enum RpcSchema
{
    Chat,
    Appearance,
    Spawn,
    PlayerState,
    StringFloat,
    Notification
}

internal static class RpcPacket
{
    internal const int MaxBytes = 65536;
    internal const float MaxCoordinate = 1000000f;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal readonly record struct Header(int ObjectId, byte Component, int PayloadOffset, int PayloadLength);

    internal static bool TryHeader(ReadOnlySpan<byte> data, bool reliable, out Header header)
    {
        header = default;
        Cursor cursor = new(data);
        if (!cursor.Int(out var objectId) ||
            objectId < 0 ||
            objectId >= 65535 ||
            !cursor.Byte(out var spawned) ||
            spawned != 1 ||
            !cursor.Byte(out var component))
        {
            return false;
        }

        int length = cursor.Remaining;
        if (reliable && (!cursor.Int(out length) || length < 1 || length > cursor.Remaining))
        {
            return false;
        }

        if (length < 1 || length > MaxBytes)
        {
            return false;
        }

        header = new Header(objectId, component, cursor.Position, length);

        return true;
    }

    internal static bool TryBroadcast(ReadOnlySpan<byte> data, out ushort key, out int length) =>
        TryBroadcast(data, MaxBytes, out key, out _, out length);

    internal static bool TryBroadcast(
        ReadOnlySpan<byte> data,
        int maximum,
        out ushort key,
        out int offset,
        out int length)
    {
        key = 0;
        offset = length = 0;
        if (data.Length < 2 || maximum < 1)
        {
            return false;
        }

        key = BinaryPrimitives.ReadUInt16LittleEndian(data);
        Cursor cursor = new(data);
        if (!cursor.Skip(2) || !cursor.Int(out length) || length < 0 || length > maximum || length > cursor.Remaining)
        {
            return false;
        }

        offset = cursor.Position;
        return true;
    }

    internal static bool TryJsonBroadcast(
        ReadOnlySpan<byte> data,
        ushort expected,
        int maximum,
        out int consumed,
        out string json)
    {
        consumed = 0;
        json = null;
        if (maximum < 1 || maximum > int.MaxValue - 5 ||
            !TryBroadcast(data, maximum + 5, out ushort key, out int offset, out int length) || key != expected)
        {
            return false;
        }

        Cursor cursor = new(data.Slice(offset, length));
        if (!cursor.String(maximum, out var text) || text.Length == 0 || cursor.Remaining != 0)
        {
            return false;
        }

        try
        {
            json = StrictUtf8.GetString(text);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        consumed = offset + length;
        return true;
    }

    internal static bool ValidBody(
        ReadOnlySpan<byte> data,
        RpcSchema schema,
        bool exact,
        float coordinateLimit = MaxCoordinate)
    {
        Cursor cursor = new(data);
        bool valid = schema switch
        {
            RpcSchema.Chat => cursor.String(2048) && cursor.String(2048),
            RpcSchema.Appearance => cursor.Int(out var hat) &&
            hat >= 0 &&
            hat <= 255 &&
            cursor.Color() &&
            cursor.String(8192),
            RpcSchema.Spawn => cursor.String(256)
                && cursor.Vector(coordinateLimit)
                && cursor.Quaternion32()
                && cursor.Int(out _),
            RpcSchema.PlayerState => cursor.Vector(coordinateLimit) &&
            cursor.Quaternion32() &&
            cursor.Float() &&
            cursor.Int(out _) &&
            cursor.Int(out _) &&
            cursor.String(8192) &&
            cursor.String(8192) &&
            cursor.Float(),
            RpcSchema.StringFloat => cursor.String(512) && cursor.Float(),
            RpcSchema.Notification => cursor.String(512) &&
            cursor.String(512) &&
            cursor.String(512) &&
            cursor.String(512),
            _ => false
        };

        return valid && (!exact || cursor.Remaining == 0);
    }

    internal static bool TryWeapon(ReadOnlySpan<byte> data, bool exact, out WeaponEvent action, out float value)
    {
        action = WeaponEvent.None;
        value = 0f;
        Cursor cursor = new(data);
        if (!cursor.String(64, out var name) || !cursor.Single(out value) || exact && cursor.Remaining != 0)
        {
            return false;
        }

        action = name switch
        {
            _ when name.SequenceEqual("syncMachineGun"u8) => WeaponEvent.Automatic,
            _ when name.SequenceEqual("syncShotGun"u8) => WeaponEvent.Shotgun,
            _ when name.SequenceEqual("syncGrenadeLauncher"u8) => WeaponEvent.Launcher,
            _ when name.SequenceEqual("syncKnife"u8) => WeaponEvent.Melee,
            _ => WeaponEvent.None
        };
        return action != WeaponEvent.None;
    }

    private ref struct Cursor
    {
        private readonly ReadOnlySpan<byte> _data;

        internal int Position { get; private set; }

        internal int Remaining => _data.Length - Position;

        internal Cursor(ReadOnlySpan<byte> data)
        {
            _data = data;
            Position = 0;
        }

        internal bool Byte(out byte value)
        {
            value = 0;
            if (Remaining == 0)
            {
                return false;
            }

            value = _data[Position++];

            return true;
        }

        internal bool Int(out int value)
        {
            value = 0;
            uint packed = 0;

            for (int shift = 0; shift < 35; shift += 7)
            {
                if (!Byte(out var current) || shift == 28 && current > 15)
                {
                    return false;
                }

                packed |= (uint)(current & 127) << shift;
                if ((current & 128) != 0)
                {
                    continue;
                }

                value = (int)(packed >> 1) ^ -(int)(packed & 1);

                return true;
            }

            return false;
        }

        internal bool Skip(int count)
        {
            if (count < 0 || count > Remaining)
            {
                return false;
            }

            Position += count;
            return true;
        }

        internal bool String(int maximum)
        {
            return Int(out var length) && length >= 0 &&
                length <= maximum && Skip(length);
        }

        internal bool String(int maximum, out ReadOnlySpan<byte> value)
        {
            value = default;
            if (!Int(out int length) || length < 0 || length > maximum || length > Remaining)
            {
                return false;
            }

            value = _data.Slice(Position, length);
            Position += length;
            return true;
        }

        internal bool Single(out float value)
        {
            value = 0f;
            if (Remaining < 4)
            {
                return false;
            }

            value = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(Position, 4)));
            Position += 4;
            return float.IsFinite(value);
        }

        internal bool Float(bool color = false)
        {
            if (Remaining < 4)
            {
                return false;
            }

            float value = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(
                Position,
                4)));
            Position += 4;

            return float.IsFinite(value) && (!color || value >= 0f && value <= 1f);
        }

        internal bool Coordinate(float limit) => Single(out float value) && Math.Abs(value) <= limit;

        internal bool Vector(float limit) => Coordinate(limit) && Coordinate(limit) && Coordinate(limit);

        internal bool Quaternion32()
        {
            if (Remaining < 4)
            {
                return false;
            }

            uint packed = BinaryPrimitives.ReadUInt32LittleEndian(_data.Slice(Position, 4));
            Position += 4;
            float x = QuaternionComponent(packed & 1023);
            float y = QuaternionComponent((packed >> 10) & 1023);
            float z = QuaternionComponent((packed >> 20) & 1023);
            return 1f - x * x - y * y - z * z >= 0f;
        }

        private static float QuaternionComponent(uint packed)
        {
            const float range = 0.7071065306663513f;
            float value = packed * range / 511f;
            return value > range ? value - 1.4142130613327026f : value;
        }

        internal bool Color() => Float(true) && Float(true) && Float(true);
    }
}
