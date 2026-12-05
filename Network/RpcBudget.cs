namespace NullServers.Network;

internal enum RpcCategory
{
    General,
    Chat,
    Appearance,
    Spawn,
    Notification,
    Broadcast,
    Voice
}

internal sealed class RpcBudget
{
    internal const int MaxMethodBudgets = 512;
    internal const int MaxLiveObjects = 1024;
    internal const int MaxLiveActors = 64;
    internal const int MaxRoomActors = 256;
    internal const int MaxRoomObjects = 4096;
    private readonly TrafficBudget _calls;
    private readonly TrafficBudget _bytes;
    private readonly TrafficBudget _actors;
    private readonly TrafficBudget _consoleActors;
    private readonly TrafficBudget _objects;
    private readonly TrafficBudget _weaponCalls;
    private readonly TrafficBudget _weaponBytes;
    private readonly TrafficBudget _notifications;
    private readonly Dictionary<WeaponEvent, (float Scale, TrafficBudget Budget)> _weapons = new();
    private double _weaponFloodAt;
    private double _noticeFloodAt;
    private double _spawnFloodAt;
    private int _weaponDrops;
    private int _noticeDrops;
    private int _spawnDrops;
    private readonly Dictionary<(IntPtr Type, uint Method), TrafficBudget> _methods = new();
    private double _malformedAt;
    private int _malformed;
    private double _firstDrop;
    private long _dropSecond = -1;
    private int _drops;
    private int _floodSeconds;
    private double _burstAt;
    private int _burstDrops;

    internal RpcBudget(double now)
    {
        _calls = new TrafficBudget(600, 1200, now);
        _bytes = new TrafficBudget(256 * 1024, 512 * 1024, now);
        _actors = new TrafficBudget(1, 3, now);
        _consoleActors = new TrafficBudget(12, 32, now);
        _objects = new TrafficBudget(40, 80, now);
        _weaponCalls = new TrafficBudget(1000, 2000, now);
        _weaponBytes = new TrafficBudget(256 * 1024, 512 * 1024, now);
        _notifications = new TrafficBudget(8, 20, now);
        _malformedAt = now;
    }

    internal bool AllowPacket(double now, int bytes, bool approvedWeapon = false) => bytes >= 0 &&
        (approvedWeapon ? _weaponCalls.Spend(1, now)
            && _weaponBytes.Spend(bytes, now) : _calls.Spend(1, now) && _bytes.Spend(bytes, now));

    internal bool AllowWeapon(double now, WeaponEvent action, float fireRate = 1f, float reloadSpeed = 1f)
    {
        if (action == WeaponEvent.None)
        {
            return false;
        }

        float scale = action == WeaponEvent.Launcher ? reloadSpeed : fireRate;
        scale = float.IsFinite(scale) ? Math.Clamp(scale, 1f, 256f) : 1f;
        if (!_weapons.TryGetValue(action, out var entry) || entry.Scale != scale)
        {
            var (rate, burst) = action switch
            {
                WeaponEvent.Launcher => (6d, 8d),
                WeaponEvent.Automatic => (200d, 400d),
                _ => (100d, 200d)
            };
            entry = (scale, new TrafficBudget(rate * scale, burst * scale, now));
            _weapons[action] = entry;
        }

        return entry.Budget.Spend(1, now);
    }

    internal bool AllowNotification(double now) => _notifications.Spend(1, now);

    internal bool WeaponFlood(double now) => RepeatedFlood(now, ref _weaponFloodAt, ref _weaponDrops);

    internal bool NotificationFlood(double now) => RepeatedFlood(now, ref _noticeFloodAt, ref _noticeDrops);

    internal bool SpawnFlood(double now) => RepeatedFlood(now, ref _spawnFloodAt, ref _spawnDrops, 64);

    internal static bool WithinObjectLimits(
        int objects,
        int actors,
        int roomActors,
        bool actor,
        bool trusted,
        int roomObjects = 0) =>
        trusted
            || objects < MaxLiveObjects
                && roomObjects < MaxRoomObjects
                && (!actor || actors < MaxLiveActors && roomActors < MaxRoomActors);

    private static bool RepeatedFlood(double now, ref double at, ref int count, int threshold = 16)
    {
        if (now - at > 1d)
        {
            at = now;
            count = 0;
        }

        return ++count >= threshold;
    }

    internal bool AllowObject(double now, bool actor, bool console = false)
    {
        return (!actor || (console ? _consoleActors : _actors).Spend(1, now)) && _objects.Spend(1, now);
    }

    internal bool AllowMethod(double now, IntPtr type, uint method, RpcCategory category)
    {
        var key = (type, method);
        if (!_methods.TryGetValue(key, out var bucket))
        {
            if (_methods.Count >= MaxMethodBudgets)
            {
                return false;
            }

            var (rate, burst) = category switch
            {
                RpcCategory.Chat => (3, 10),
                RpcCategory.Appearance => (5, 12),
                RpcCategory.Spawn => (12, 32),
                RpcCategory.Notification => (8, 20),
                RpcCategory.Broadcast => (20, 50),
                RpcCategory.Voice => (60, 120),
                _ => (200, 400)
            };

            _methods[key] = bucket = new TrafficBudget(rate, burst, now);
        }

        return bucket.Spend(1, now);
    }

    internal bool Malformed(double now)
    {
        if (now - _malformedAt > 10)
        {
            _malformedAt = now;
            _malformed = 0;
        }

        return ++_malformed >= 8;
    }

    internal bool Flood(double now)
    {
        if (now - _burstAt > 1)
        {
            _burstAt = now;
            _burstDrops = 0;
        }

        if (++_burstDrops >= 64)
        {
            return true;
        }

        long second = (long)Math.Floor(now);
        if (second != _dropSecond)
        {
            if (second == _dropSecond + 1 && _drops >= 10)
            {
                _floodSeconds++;
            }
            else
            {
                _floodSeconds = 0;
                _firstDrop = now;
            }

            _dropSecond = second;
            _drops = 0;
        }

        return ++_drops >= 10 && _floodSeconds >= 2 && now - _firstDrop >= 2;
    }
}
