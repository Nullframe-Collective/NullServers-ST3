using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Object;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Relay;
using Il2CppInterop.Runtime;
using MelonLoader;
using NullServers.Network;
using NullServers.Sandbox;
using UnityEngine;

namespace NullServers.Server;

internal sealed class AntiCheat
{
    private enum Rejection
    {
        Malformed,
        Flood,
        WeaponFlood,
        NotificationFlood,
        SpawnFlood,
        Prohibited,
        Throttled,
        Dropped
    }

    internal sealed class Client
    {
        internal NetworkConnection Connection;
        internal string Account;
        internal string Nickname;
        internal RpcBudget Budget;
        internal readonly Dictionary<int, NetworkObject> Objects = new();
        internal readonly HashSet<int> Actors = new();
        internal string PendingBan;
        internal bool Removed;
        internal int Cleaned;
        internal int CleanupFailed;
        internal float NextLog;
        internal float NextReport;
    }

    internal sealed record Frame(PooledReader Reader, Client Client, int End, bool Reliable)
    {
        internal bool ExpensiveSpawn;
        internal bool ConsoleSpawn;
        internal bool ActorSpawn;
        internal bool SpawnReserved;
        internal bool NotificationChecked;
    }

    internal readonly record struct SpawnScope(bool Expensive, bool Actor, bool Reserved);

    [ThreadStatic] private static Frame _frame;
    private static AntiCheat _instance;
    private readonly ServerControl _control;
    private readonly MelonLogger.Instance _logger;
    private readonly Dictionary<int, Client> _clients = new();
    private readonly Dictionary<IntPtr, RpcCategory> _categories = new();
    private readonly Dictionary<int, NetworkObject> _objects = new();
    private readonly Dictionary<int, NetworkObject> _actors = new();
    private readonly Queue<Client> _pending = new();
    private readonly Queue<Client> _cleanup = new();
    private TrafficBudget _roomCalls = new(10000, 20000);
    private TrafficBudget _roomBytes = new(4 * 1024 * 1024, 8 * 1024 * 1024);
    private bool _active;
    private string _roomId;
    private float _nextMaintenance;

    internal int Blocked { get; private set; }
    internal int Removed { get; private set; }

    internal AntiCheat(ServerControl control, MelonLogger.Instance logger)
    {
        _instance = this;
        _control = control;
        _logger = logger;
    }

    internal void Update()
    {
        RefreshRoom();

        if (!_active)
        {
            return;
        }

        for (int bans = 0; bans < 4 && _pending.TryDequeue(out var blocked); bans++)
        {
            if (!blocked.Removed &&
                _control.RemoveAbusivePlayer(blocked.Connection, blocked.Account, blocked.Nickname, blocked.PendingBan))
            {
                blocked.Removed = true;
                Removed++;
                _cleanup.Enqueue(blocked);
            }
        }

        Cleanup();
        if (Time.unscaledTime < _nextMaintenance)
        {
            return;
        }

        _nextMaintenance = Time.unscaledTime + 1f;

        foreach (var entry in _objects.ToArray())
        {
            if (!entry.Value || !entry.Value.IsServerInitialized || entry.Value.ObjectId != entry.Key)
            {
                _objects.Remove(entry.Key);
                _actors.Remove(entry.Key);
            }
        }

        foreach (var pair in _clients.ToArray())
        {
            Client client = pair.Value;
            if (!_control.Manager.ServerManager.Clients.TryGetValue(pair.Key, out var current) ||
                current.Pointer != client.Connection.Pointer ||
                !current.IsValid)
            {
                _clients.Remove(pair.Key);
                continue;
            }

            foreach (var entry in client.Objects.ToArray())
            {
                if (!entry.Value || !entry.Value.IsServerInitialized || entry.Value.ObjectId != entry.Key)
                {
                    client.Objects.Remove(entry.Key);
                    client.Actors.Remove(entry.Key);
                }
            }
        }
    }

    private void RefreshRoom()
    {
        _active = _control.CanManage;

        string room = _active ? _control.Room.Id : null;
        if (_roomId != room)
        {
            _roomId = room;
            _clients.Clear();
            _pending.Clear();
            _cleanup.Clear();
            _roomCalls = new TrafficBudget(10000, 20000, Time.unscaledTime);
            _roomBytes = new TrafficBudget(4 * 1024 * 1024, 8 * 1024 * 1024, Time.unscaledTime);
            _objects.Clear();
            _actors.Clear();
            Blocked = Removed = 0;
        }
    }

    private void Cleanup()
    {
        var objects = _control.Manager.ServerManager.Objects.Spawned;
        long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 250;
        int processed = 0;

        while (processed < 32 && _cleanup.TryPeek(out var client))
        {
            if (client.Objects.Count == 0)
            {
                client.Actors.Clear();
                _cleanup.Dequeue();
                _logger.Warning($"AntiCheat cleanup for client {client.Connection.ClientId}: removed {client.Cleaned}, failed {client.CleanupFailed}; current round preserved.");
                continue;
            }

            var entry = client.Objects.First();
            client.Objects.Remove(entry.Key);
            client.Actors.Remove(entry.Key);
            processed++;

            if (objects.TryGetValue(entry.Key, out var current) && current &&
                current.Pointer == entry.Value.Pointer && !current.IsSceneObject)
            {
                try
                {
                    NetworkSpawner.Despawn(current.gameObject);
                    client.Cleaned++;
                }
                catch (Il2CppException)
                {
                    client.CleanupFailed++;
                }
            }

            if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadline)
            {
                break;
            }
        }
    }

    private bool AllowSharedTraffic(int bytes, bool approvedWeapon = false) => approvedWeapon ||
        _roomCalls.Spend(1, Time.unscaledTime) && _roomBytes.Spend(bytes, Time.unscaledTime);

    private Client For(NetworkConnection connection)
    {
        RefreshRoom();

        if (!_active
            || connection == null
            || connection.ClientId == 0
            || !connection.IsAuthenticated
            || !connection.IsValid)
        {
            return null;
        }

        if (_clients.TryGetValue(connection.ClientId, out var client)
            && client.Connection.Pointer == connection.Pointer)
        {
            return client;
        }

        if (!_control.Manager.ServerManager.Clients.TryGetValue(connection.ClientId, out var current) ||
            current.Pointer != connection.Pointer)
        {
            return null;
        }

        _control.TryIdentity(connection.ClientId, out var identity);

        return _clients[connection.ClientId] = new Client
        {
            Connection = connection,
            Account = identity != null && !identity.IsGuest ? identity.Username : null,
            Nickname = _control.PlayerName(connection.ClientId, identity),
            Budget = new RpcBudget(Time.unscaledTime)
        };
    }

    private static bool Data(PooledReader reader, out ReadOnlySpan<byte> data)
    {
        data = default;

        var buffer = reader?._buffer;
        if (buffer == null ||
            reader.Position < 0 ||
            reader.Remaining < 0 ||
            reader.Position > buffer.Length - reader.Remaining)
        {
            return false;
        }

        data = buffer.AsSpan().Slice(reader.Position, reader.Remaining);

        return true;
    }

    private static bool Purge(PooledReader reader)
    {
        reader.Skip(Math.Max(0, reader.Remaining));
        return false;
    }

    private static bool Skip(Frame frame, PooledReader reader)
    {
        if (frame.Reliable &&
            frame.Reader.Pointer == reader.Pointer &&
            frame.End >= reader.Position &&
            frame.End - reader.Position <= reader.Remaining)
        {
            reader.Skip(frame.End - reader.Position);
            return false;
        }

        return Purge(reader);
    }

    private bool Reject(Client client, PooledReader reader, string reason, Rejection rejection)
    {
        Blocked++;

        float now = Time.unscaledTime;
        bool queueBan = rejection switch
        {
            Rejection.Malformed => client.Budget.Malformed(now),
            Rejection.Flood => client.Budget.Flood(now),
            Rejection.WeaponFlood => client.Budget.WeaponFlood(now),
            Rejection.NotificationFlood => client.Budget.NotificationFlood(now),
            Rejection.SpawnFlood => client.Budget.SpawnFlood(now),
            Rejection.Prohibited => true,
            _ => false
        };

        if (queueBan && client.PendingBan == null)
        {
            _control.TryIdentity(client.Connection.ClientId, out var identity);
            if (client.Account == null && identity != null && !identity.IsGuest)
            {
                client.Account = identity.Username;
            }

            client.Nickname = _control.PlayerName(client.Connection.ClientId, identity, client.Nickname);
            client.PendingBan = reason;
            _pending.Enqueue(client);
            _logger.Warning($"AntiCheat queued ban for client {client.Connection.ClientId}: {reason}.");
        }

        if (rejection == Rejection.Dropped && now >= client.NextLog)
        {
            client.NextLog = now + 5f;
            _logger.Debug($"AntiCheat dropped unreliable data from client {client.Connection.ClientId}: {reason}.");
        }
        else if (now >= client.NextLog)
        {
            client.NextLog = now + 5f;
            string action = rejection == Rejection.Throttled ? "throttled" : "blocked";
            _logger.Warning($"AntiCheat {action} client {client.Connection.ClientId}: {reason}.");
        }

        return rejection == Rejection.Throttled && _frame is { } frame ? Skip(frame, reader) : Purge(reader);
    }

    internal static bool BeforeRpc(PooledReader reader, NetworkConnection conn, Channel channel, out Frame __state)
    {
        __state = _frame;
        _frame = null;

        AntiCheat instance = _instance;
        Client client = instance?.For(conn);
        if (client == null)
        {
            return true;
        }

        if (client.PendingBan != null)
        {
            return Purge(reader);
        }

        if (!Data(reader, out var data) || !RpcPacket.TryHeader(data, channel == Channel.Reliable, out var header))
        {
            return instance.Reject(client, reader, "invalid RPC header or length", Rejection.Malformed);
        }

        bool found = instance._control.Manager.ServerManager.Objects.Spawned.TryGetValue(
            header.ObjectId,
            out var target) &&
            target && target.NetworkBehaviours != null && header.Component < target.NetworkBehaviours.Count;
        NetworkBehaviour behaviour = found ? target.NetworkBehaviours[header.Component] : null;
        found &= behaviour;
        bool approvedWeapon = false;
        if (behaviour && behaviour.TryCast<PlayerNetworkController>() &&
            WeaponPayload(
                behaviour,
                data.Slice(header.PayloadOffset, header.PayloadLength),
                channel == Channel.Reliable,
                out var action,
                out _))
        {
            var rates = SandboxWorld.AuthorizedWeaponRates(conn.ClientId);
            approvedWeapon = (action == WeaponEvent.Launcher ? rates.Reload : rates.Fire) > 1f;
        }

        if (!client.Budget.AllowPacket(Time.unscaledTime, header.PayloadOffset + header.PayloadLength, approvedWeapon))
        {
            return instance.Reject(client, reader, "RPC traffic limit", Rejection.Flood);
        }

        if (!instance.AllowSharedTraffic(header.PayloadOffset + header.PayloadLength, approvedWeapon))
        {
            return instance.Reject(client, reader, "shared room traffic limit", Rejection.Throttled);
        }

        if (!found)
        {
            instance.Blocked++;

            if (channel == Channel.Reliable)
            {
                reader.Skip(header.PayloadOffset + header.PayloadLength);
            }
            else
            {
                Purge(reader);
            }

            return false;
        }

        _frame = new Frame(
            reader,
            client,
            reader.Position + header.PayloadOffset + header.PayloadLength,
            channel == Channel.Reliable);

        return true;
    }

    internal static bool BeforeBroadcast(
        PooledReader reader,
        NetworkConnection conn,
        Channel channel,
        out Frame __state)
    {
        __state = _frame;
        _frame = null;

        AntiCheat instance = _instance;
        Client client = instance?.For(conn);
        if (client == null)
        {
            return true;
        }

        if (client.PendingBan != null)
        {
            return Purge(reader);
        }

        if (!Data(reader, out var data))
        {
            return instance.Reject(client, reader, "invalid broadcast data", Rejection.Malformed);
        }

        if (data.Length == 0)
        {
            instance.ReportBroadcast(client, channel, reader, 0, 0, data);
            return instance.Reject(client, reader, "empty broadcast", Rejection.Dropped);
        }

        ushort key = data.Length >= 2 ? System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(data) : (ushort)0;
        bool own = OwnBroadcast(key, channel);
        int maximum = own ? OwnBroadcastMaximum(key) + 5 : RpcPacket.MaxBytes;
        if (!RpcPacket.TryBroadcast(data, maximum, out key, out int offset, out int length))
        {
            instance.ReportBroadcast(client, channel, reader, key, length, data);
            return instance.Reject(client, reader, "invalid broadcast length",
                channel == Channel.Reliable ? Rejection.Malformed : Rejection.Dropped);
        }

        if (!client.Budget.AllowPacket(Time.unscaledTime, offset + length))
        {
            return instance.Reject(client, reader, "broadcast traffic limit", Rejection.Flood);
        }

        if (!instance.AllowSharedTraffic(offset + length))
        {
            return instance.Reject(client, reader, "shared room traffic limit", Rejection.Throttled);
        }

        if (!own && !instance._control.Manager.ServerManager._broadcastHandlers.ContainsKey(key))
        {
            instance.Blocked++;
            reader.Skip(offset + length);
            return false;
        }

        RpcCategory category = key == VoicePacket.BroadcastId ? RpcCategory.Voice : RpcCategory.Broadcast;
        if (!client.Budget.AllowMethod(Time.unscaledTime, IntPtr.Zero, key, category))
        {
            return instance.Reject(client, reader, "broadcast traffic limit", Rejection.Flood);
        }

        _frame = new Frame(reader, client, reader.Position + offset + length, true);

        return true;
    }

    private static bool OwnBroadcast(ushort key, Channel channel)
    {
        if (!Players.PlayerProfiles.ReadsMessages)
        {
            return false;
        }

        if (key is VoicePacket.BroadcastId or SandboxMessage.BroadcastId)
        {
            return true;
        }

        return channel == Channel.Reliable && key is Players.ProfilePacket.BroadcastId or FrameworkMessage.BroadcastId or
            Content.ContentMessage.BroadcastId or HatPacket.BroadcastId or ServerMessage.BroadcastId or Room.RoundSignal.BroadcastId;
    }

    private static int OwnBroadcastMaximum(ushort key) => key switch
    {
        Players.ProfilePacket.BroadcastId => Players.ProfilePacket.MaxBytes,
        FrameworkMessage.BroadcastId => FrameworkMessage.MaxBytes,
        Content.ContentMessage.BroadcastId => Content.ContentMessage.MaxBytes,
        VoicePacket.BroadcastId => VoicePacket.MaxBytes,
        SandboxMessage.BroadcastId => SandboxMessage.MaxBytes,
        HatPacket.BroadcastId => HatPacket.MaxBytes,
        ServerMessage.BroadcastId => ServerMessage.MaxBytes,
        Room.RoundSignal.BroadcastId => Room.RoundSignal.MaxBytes,
        _ => 0
    };

    internal static void InvalidOwnBroadcast(PooledReader reader)
    {
        Frame frame = _frame;
        if (frame == null || frame.Reader.Pointer != reader.Pointer)
        {
            return;
        }

        _instance.Reject(frame.Client, reader, "invalid Nullframe broadcast body", Rejection.Malformed);
    }

    private void ReportBroadcast(
        Client client,
        Channel channel,
        PooledReader reader,
        ushort key,
        int length,
        ReadOnlySpan<byte> data)
    {
        float now = Time.unscaledTime;
        if (!DebugLog.Enabled || now < client.NextReport)
        {
            return;
        }

        client.NextReport = now + 5f;
        var buffer = reader._buffer;
        int position = reader.Position;
        int from = Math.Max(0, position - 24);
        string before = buffer != null
            && position <= buffer.Length ? Convert.ToHexString(buffer.AsSpan().Slice(from, position - from)) : "?";
        string start = Convert.ToHexString(data.Slice(0, Math.Min(16, data.Length)));
        _logger.Msg($"Unreadable broadcast from client {client.Connection.ClientId}: key 0x{key:X4}, {channel}, " +
            $"length {length}, {data.Length} bytes left, at {position} of {reader.Length}, before {before}, starts {start}.");
    }

    internal static bool BeforeMethod(NetworkBehaviour __instance, PooledReader reader)
    {
        Frame frame = _frame;
        if (frame == null || frame.Reader.Pointer != reader.Pointer)
        {
            return true;
        }

        AntiCheat instance = _instance;
        byte size = __instance._rpcHashSize;
        int remaining = frame.End - reader.Position;

        if (size is not (1 or 2) || remaining < size || !Data(reader, out var data) || remaining > data.Length)
        {
            return instance.Reject(frame.Client, reader, "truncated RPC method", Rejection.Malformed);
        }

        uint hash = (uint)(size == 1 ? data[0] : data[0] | data[1] << 8);
        if (!__instance._serverRpcDelegates.ContainsKey(hash))
        {
            return instance.Reject(frame.Client, reader, "unregistered RPC method", Rejection.Malformed);
        }

        IntPtr type = IL2CPP.il2cpp_object_get_class(__instance.Pointer);
        if (!instance._categories.TryGetValue(type, out var category))
        {
            instance._categories[type] = category = __instance.TryCast<MultiplayerChat>() ? RpcCategory.Chat :
                __instance.TryCast<SyncCustomization>() ? RpcCategory.Appearance :
                __instance.TryCast<Volume>() ? RpcCategory.Spawn :
                __instance.TryCast<WhoKilledWho>() ? RpcCategory.Notification : RpcCategory.General;
        }

        if (__instance.TryCast<PlayerNetworkController>() && !__instance.OwnerMatches(frame.Client.Connection))
        {
            instance.Blocked++;
            return Skip(frame, reader);
        }

        if (!SandboxWorld.AllowsFrozenRpc(frame.Client.Connection.ClientId, __instance, hash))
        {
            instance.Blocked++;
            return Skip(frame, reader);
        }

        bool weapon = false;
        if (__instance.TryCast<PlayerNetworkController>() && hash == 3)
        {
            ReadOnlySpan<byte> body = data.Slice(size, remaining - size);
            if (!RpcPacket.ValidBody(body, RpcSchema.StringFloat, frame.Reliable))
            {
                return instance.Reject(frame.Client, reader, "invalid weapon event data", Rejection.Malformed);
            }

            if (RpcPacket.TryWeapon(body, frame.Reliable, out var action, out float value))
            {
                weapon = true;
                double maximumSpeed = 20000d * SandboxWorld.AuthorizedProjectileSpeed(frame.Client.Connection.ClientId);
                if (action == WeaponEvent.Launcher && (value < 0f || value > maximumSpeed))
                {
                    return instance.Reject(
                        frame.Client,
                        reader,
                        "invalid projectile launch speed",
                        Rejection.Malformed);
                }

                var rates = SandboxWorld.AuthorizedWeaponRates(frame.Client.Connection.ClientId);
                if (!frame.Client.Budget.AllowWeapon(Time.unscaledTime, action, rates.Fire, rates.Reload))
                {
                    return instance.Reject(
                        frame.Client,
                        reader,
                        "weapon projectile or firing RPC flood",
                        Rejection.WeaponFlood);
                }
            }
        }

        if (category == RpcCategory.Notification)
        {
            if (!NotificationBudget(frame))
            {
                return false;
            }
        }
        else if (!weapon
            && !frame.Client.Budget.AllowMethod(Time.unscaledTime, type, category == RpcCategory.General
                ? hash
                : 0, category))
        {
            return instance.Reject(
                frame.Client,
                reader,
                "RPC method rate limit",
                category == RpcCategory.Spawn ? Rejection.Throttled : Rejection.Flood);
        }

        frame.ExpensiveSpawn = category == RpcCategory.Spawn || __instance.TryCast<RoomMultiplayerMenu>();

        if (category == RpcCategory.Notification &&
            instance._control.Compatibility is { Ready: true } compatibility &&
            !compatibility.Allows(frame.Client.Connection))
        {
            return Skip(frame, reader);
        }

        if (category == RpcCategory.Notification &&
            !RpcPacket.ValidBody(data.Slice(size, remaining - size), RpcSchema.Notification, frame.Reliable))
        {
            return instance.Reject(frame.Client, reader, "invalid notification data", Rejection.Malformed);
        }

        return true;
    }

    private static bool WeaponPayload(
        NetworkBehaviour behaviour,
        ReadOnlySpan<byte> data,
        bool exact,
        out WeaponEvent action,
        out float value)
    {
        action = WeaponEvent.None;
        value = 0f;
        int size = behaviour._rpcHashSize;
        if (size is not (1 or 2) || data.Length < size)
        {
            return false;
        }

        uint hash = (uint)(size == 1 ? data[0] : data[0] | data[1] << 8);
        return hash == 3 && RpcPacket.TryWeapon(data[size..], exact, out action, out value);
    }

    private static bool NotificationBudget(Frame frame)
    {
        if (frame.NotificationChecked)
        {
            return true;
        }

        frame.NotificationChecked = true;
        return frame.Client.Budget.AllowNotification(Time.unscaledTime) ||
            _instance.Reject(
                frame.Client,
                frame.Reader,
                "WhoKilledWho notification RPC flood",
                Rejection.NotificationFlood);
    }

    internal static bool CheckNotification(PooledReader reader)
    {
        if (!Check(reader, RpcSchema.Notification))
        {
            return false;
        }

        Frame frame = _frame;
        return frame == null || frame.Reader.Pointer != reader.Pointer || NotificationBudget(frame);
    }

    private static bool Check(PooledReader reader, RpcSchema schema)
    {
        Frame frame = _frame;
        if (frame == null || frame.Reader.Pointer != reader.Pointer)
        {
            return true;
        }

        int length = frame.End - reader.Position;
        if (!Data(reader, out var data) || length < 0 || length > data.Length)
        {
            return _instance.Reject(frame.Client, reader, "invalid RPC body bounds", Rejection.Malformed);
        }

        ReadOnlySpan<byte> body = data.Slice(0, length);
        if (RpcPacket.ValidBody(body, schema, frame.Reliable))
        {
            return true;
        }

        bool distant = schema is RpcSchema.Spawn or RpcSchema.PlayerState &&
            RpcPacket.ValidBody(body, schema, frame.Reliable, float.MaxValue);
        return _instance.Reject(frame.Client, reader, distant
            ? "unsafe world coordinate"
            : "invalid " + schema + " data",
            distant ? Rejection.Throttled : Rejection.Malformed);
    }

    internal static bool CheckChat(PooledReader __0) => Check(__0, RpcSchema.Chat);

    internal static bool CheckAppearance(PooledReader __0) => Check(__0, RpcSchema.Appearance);

    internal static bool CheckSpawn(PooledReader __0)
    {
        if (!Check(__0, RpcSchema.Spawn))
        {
            return false;
        }

        if (_frame?.Reader.Pointer == __0.Pointer)
        {
            _frame.ConsoleSpawn = true;
        }

        return true;
    }

    internal static bool CheckPlayerState(PooledReader __0) => Check(__0, RpcSchema.PlayerState);

    internal static bool CheckStringFloat(PooledReader __0) => Check(__0, RpcSchema.StringFloat);

    internal static void AfterAllocationCheck(Reader __instance, bool __result)
    {
        if (__result && _frame?.Reader.Pointer == __instance.Pointer)
        {
            _instance.Reject(_frame.Client, _frame.Reader, "invalid allocation size", Rejection.Malformed);
        }
    }

    internal static bool BeforeSpawnPrefab(
        GameObject __0,
        ref Vector3 __1,
        NetworkConnection __3,
        out SpawnScope __state)
    {
        __state = new SpawnScope(
            _frame?.ExpensiveSpawn == true,
            _frame?.ActorSpawn == true,
            _frame?.SpawnReserved == true);

        if (!__0)
        {
            return true;
        }

        bool avatar = __0.GetComponentInChildren(Il2CppType.Of<PlayerNetworkController>(), true) ||
                      __0.GetComponentInChildren(Il2CppType.Of<PlayerMonster>(), true);
        NetworkConnection owner = _frame?.Client.Connection ?? __3;
        if (owner != null && SandboxWorld.Frozen(owner.ClientId))
        {
            if (!avatar)
            {
                return false;
            }

            SandboxWorld.ClampFrozenSpawn(owner.ClientId, ref __1);
        }

        if (avatar && _instance._control.Nullframe && _instance._control.CanManage && owner != null && owner.ClientId != RelayProtocol.HostPlayerId &&
            !_instance._control.Compatibility.Allows(owner))
        {
            if (_frame != null)
            {
                return _instance.Reject(
                    _frame.Client,
                    _frame.Reader,
                    "framework compatibility is not confirmed",
                    Rejection.Throttled);
            }

            return false;
        }

        if (_frame == null)
        {
            return true;
        }

        if (_frame.Client.PendingBan != null)
        {
            return false;
        }

        if (__0.GetComponentInChildren(Il2CppType.Of<RoomMultiplayerMenu>(), true) ||
            __0.GetComponentInChildren(Il2CppType.Of<NetBootstrap>(), true) ||
            __0.GetComponentInChildren(Il2CppType.Of<NetworkManager>(), true))
        {
            return _instance.Reject(
                _frame.Client,
                _frame.Reader,
                "forbidden network prefab: " + __0.name,
                Rejection.Prohibited);
        }

        _frame.ActorSpawn = avatar || __0.GetComponentInChildren(Il2CppType.Of<Bot>(), true) ||
            __0.GetComponentInChildren(Il2CppType.Of<BossBot>(), true) || __0.GetComponentInChildren(
                Il2CppType.Of<CustardBot>(),
                true);
        _frame.ExpensiveSpawn |= avatar || _frame.ActorSpawn;
        if (!ReserveObject(_frame))
        {
            return false;
        }

        _frame.SpawnReserved = true;
        return true;
    }

    internal static void AfterSpawned(NetworkObject __result)
    {
        if (_frame != null && __result && __result.IsServerInitialized && !__result.IsSceneObject)
        {
            _frame.Client.Objects[__result.ObjectId] = __result;
            _instance._objects[__result.ObjectId] = __result;
            if (_frame.ActorSpawn)
            {
                _frame.Client.Actors.Add(__result.ObjectId);
                _instance._actors[__result.ObjectId] = __result;
            }
        }
    }

    internal static void AfterSpawnPrefab(SpawnScope __state)
    {
        if (_frame != null)
        {
            _frame.ExpensiveSpawn = __state.Expensive;
            _frame.ActorSpawn = __state.Actor;
            _frame.SpawnReserved = __state.Reserved;
        }
    }

    internal static bool BeforeObjectSpawn(ref bool __result)
    {
        Frame frame = _frame;
        if (frame == null)
        {
            return true;
        }

        if (frame.SpawnReserved)
        {
            frame.SpawnReserved = false;
            if (frame.Client.PendingBan == null)
            {
                return true;
            }

            __result = false;
            return false;
        }

        if (ReserveObject(frame))
        {
            return true;
        }

        __result = false;
        return false;
    }

    private static bool ReserveObject(Frame frame)
    {
        if (frame.Client.PendingBan != null)
        {
            return false;
        }

        bool trusted = _instance._control.Access.IsAdministrator(frame.Client.Connection.ClientId);
        int roomActors = _instance._actors.Count;
        if (!RpcBudget.WithinObjectLimits(
            frame.Client.Objects.Count,
            frame.Client.Actors.Count,
            roomActors,
            frame.ActorSpawn,
            trusted,
            _instance._objects.Count))
        {
            return _instance.Reject(frame.Client, frame.Reader, "active network object quota", Rejection.Throttled);
        }

        if (!frame.Client.Budget.AllowObject(Time.unscaledTime, frame.ExpensiveSpawn, frame.ConsoleSpawn))
        {
            return _instance.Reject(frame.Client, frame.Reader, "network object spawn flood",
                trusted ? Rejection.Throttled : Rejection.SpawnFlood);
        }

        return true;
    }

    internal static Exception AfterPacket(Exception __exception, Frame __state)
    {
        Frame frame = _frame;
        try
        {
            if (__exception != null && frame != null && !ReferenceEquals(frame, __state) &&
                __exception is Il2CppException or ArgumentException or IndexOutOfRangeException or OverflowException)
            {
                _instance.Reject(
                    frame.Client,
                    frame.Reader,
                    "RPC or broadcast parser rejected malformed data",
                    Rejection.Malformed);
                return null;
            }

            return __exception;
        }
        finally
        {
            _frame = __state;
        }
    }
}
