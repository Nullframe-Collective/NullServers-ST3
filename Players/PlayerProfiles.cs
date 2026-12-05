using System.Text.Json;
using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Managing.Client;
using Il2CppFishNet.Managing.Server;
using Il2CppFishNet.Object;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;
using MelonLoader;
using MelonLoader.Utils;
using NullServers.Content;
using NullServers.Network;
using NullServers.Room;
using UnityEngine;

namespace NullServers.Players;

internal sealed record NoticeName(PlayerProfile Profile, string Tag);

internal sealed class PlayerProfiles
{
    private static PlayerProfiles _instance;
    private readonly RelaySession _session;

    internal OfficialProfiles Official { get; }

    private int _mtu;
    private float _nextMtuSync;
    private readonly MelonLogger.Instance _logger;
    private readonly Dictionary<int, PlayerProfile> _profiles = new();
    private readonly Dictionary<int, (IntPtr Connection, PlayerProfile Profile)> _serverProfiles = new();
    private readonly Dictionary<IntPtr, (PlayerInfo Player, PlayerProfile Profile)> _playerProfiles = new();
    private readonly Dictionary<int, float> _lastSubmission = new();
    private readonly Dictionary<int, (string Account, string Nickname, float At)> _forcedNames = new();
    private readonly Dictionary<string, float> _sentNames = new(StringComparer.Ordinal);
    private string _nicknameOverride;
    private readonly Dictionary<string, (PlayerProfile Profile, string Tag)> _chatProfiles = new();
    private (string Room, Dictionary<string, NoticeName> Profiles) _noticeProfiles;
    private readonly Dictionary<string, NoticeName> _departedNotices = new(StringComparer.Ordinal);
    private string _departedRoom;
    private static PlayerProfile _drawingProfile;
    private static string _drawingTag = "";
    private static string _drawingOutline = "";
    private static string _drawingName;
    private static string _snapName;
    private static bool _snapShadow;
    private static Vector2 _snapMain;
    private readonly string _path = Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "profile.json");
    private NetworkManager _manager;
    private string _roomId;
    private int _localId = -1;
    private float _nextUpdate;
    private float _nextSubmit;
    private bool _protocolAvailable = true;

    internal FrameworkCompatibility Compatibility { get; set; }
    internal bool ProtocolAvailable => _protocolAvailable;

    internal event Action<NetworkConnection, FrameworkMessage> FrameworkReceived;
    internal event Action<FrameworkMessage> FrameworkReceivedFromHost;
    internal event Action<PlayerProfile> LocalChanged;
    internal event Action<NetworkConnection, RoundSignal> RoundSignalReceived;
    internal event Action<RoundSignal> RoundSignalReceivedFromServer;
    internal event Action<NetworkConnection, ServerMessage> ServerMessageReceived;
    internal event Action<ServerMessage> ServerMessageReceivedFromHost;
    internal event Action<NetworkConnection, SandboxMessage> SandboxReceived;
    internal event Action<SandboxMessage> SandboxReceivedFromHost;
    internal event Action<NetworkConnection, HatPacket> HatsReceived;
    internal event Action<NetworkConnection, ContentMessage> ContentReceived;
    internal event Action<ContentMessage> ContentReceivedFromHost;
    internal event Action<HatPacket> HatsReceivedFromHost;
    internal event Action<NetworkConnection, VoicePacket> VoiceReceived;
    internal event Action<VoicePacket> VoiceReceivedFromHost;

    private bool _relayNameChecked;

    internal PlayerProfile Local { get; private set; } = PlayerProfile.Default;

    internal string AccountName => _session.Relay?.LocalIdentity?.Username;

    internal string DefaultName => UI.PrivateRelayMenu.Enabled
        ? NullRelay.Client.PlayerHandshake.Nickname is { Length: > 0 } name ? name : "Player"
        : AccountName ?? "Player";

    private bool Active => _protocolAvailable &&
                           !_session.IsSwitching &&
                           _session.Relay &&
                           _session.Relay.CurrentRoom != null;

    internal static bool ReadsMessages => _instance?.Active == true;

    internal bool CanRename => _session.IsNullFrame
        && (!UI.PrivateRelayMenu.Enabled || NullRelay.Client.PlayerHandshake.Verified);

    internal bool Ready => Active && (_session.IsNullFrame ? Compatibility?.Ready == true :
        _manager && _manager.ClientManager.Started && (_manager.ServerManager.Started || _profiles.ContainsKey(0)));

    internal bool Allows(NetworkConnection connection) => _session.IsNullFrame ? Compatibility?.Allows(connection) == true :
        Ready && connection != null && connection.IsAuthenticated &&
        (connection.ClientId == 0
            || _serverProfiles.TryGetValue(connection.ClientId, out var peer) && peer.Connection == connection.Pointer);

    internal PlayerProfiles(RelaySession session, MelonLogger.Instance logger)
    {
        _instance = this;
        _session = session;
        Official = new OfficialProfiles(session, this);
        _logger = logger;
        NullRelay.Client.PlayerHandshake.Changed += ConfirmRelayNickname;

        try
        {
            if (File.Exists(_path))
            {
                PlayerProfile saved = JsonSerializer.Deserialize<PlayerProfile>(File.ReadAllText(_path));
                if (saved != null)
                {
                    Local = saved.With(saved.Nickname);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.Warning($"Cannot load player profile: {exception.Message}");
        }
    }

    internal void Save(
        string nickname,
        string colorHex,
        NameColorMode? colorMode = null,
        string gradientColor = null,
        float? colorSpeed = null,
        string[] extraColors = null,
        bool? reverse = null,
        string chatColor = null)
    {
        PlayerProfile profile = PlayerProfile.Normalize(
            nickname,
            colorHex,
            colorMode ?? Local.ColorMode,
            gradientColor ?? Local.GradientColor,
            colorSpeed ?? Local.ColorSpeed,
            extraColors ?? Local.ExtraColors,
            reverse ?? Local.Reverse,
            chatColor ?? Local.ChatColor);
        if (NullRelay.Client.PlayerHandshake.Verified)
        {
            if (profile.Nickname != NullRelay.Client.PlayerHandshake.Nickname)
            {
                NullRelay.Client.PlayerHandshake.Rename(profile.Nickname);
            }

            profile = profile.With(NullRelay.Client.PlayerHandshake.Nickname);
        }

        if (_nicknameOverride != null)
        {
            _nicknameOverride = null;
            _nextSubmit = 0f;
        }

        if (profile.Matches(Local))
        {
            return;
        }

        Local = profile;
        LocalChanged?.Invoke(profile);
        _nextSubmit = 0f;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            File.WriteAllText(_path, JsonSerializer.Serialize(Local));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.Warning($"Cannot save player profile: {exception.Message}");
        }
    }

    private void ConfirmRelayNickname()
    {
        string name = NullRelay.Client.PlayerHandshake.Nickname;
        if (!NullRelay.Client.PlayerHandshake.Verified || string.IsNullOrEmpty(name))
        {
            _relayNameChecked = false;
            return;
        }

        if (!_relayNameChecked)
        {
            _relayNameChecked = true;
            string desired = Local.Nickname;
            if (!string.IsNullOrWhiteSpace(desired) && desired != name)
            {
                NullRelay.Client.PlayerHandshake.Rename(desired);
            }
        }

        bool changed = false;
        foreach (int id in _profiles.Keys.ToArray())
        {
            string confirmed = NullRelay.Client.PlayerHandshake.Name(id);
            if (confirmed == null || _profiles[id].Nickname == confirmed)
            {
                continue;
            }

            _profiles[id] = _profiles[id].With(confirmed);
            changed = true;
        }

        foreach (int id in _serverProfiles.Keys.ToArray())
        {
            string confirmed = NullRelay.Client.PlayerHandshake.Name(id);
            var entry = _serverProfiles[id];
            if (confirmed == null || entry.Profile.Nickname == confirmed)
            {
                continue;
            }

            _serverProfiles[id] = (entry.Connection, entry.Profile.With(confirmed));
            changed = true;
        }

        if (changed)
        {
            _playerProfiles.Clear();
            _noticeProfiles = default;
        }

        if (Local.Nickname == name || NullRelay.Client.PlayerHandshake.PendingNickname != null)
        {
            return;
        }

        Local = Local.With(name);
        _nicknameOverride = null;
        _nextSubmit = 0f;
        _playerProfiles.Clear();
        LocalChanged?.Invoke(Local);
    }

    internal void InvalidateOfficial(int id)
    {
        foreach (IntPtr key in _playerProfiles.Where(pair => pair.Value.Player
            && pair.Value.Player.ClientId == id).Select(pair => pair.Key).ToArray())
        {
            _playerProfiles.Remove(key);
        }
    }

    internal bool TryGet(int clientId, out PlayerProfile profile)
    {
        profile = null;
        return Active && _profiles.TryGetValue(clientId, out profile) || Official.TryGet(clientId, out profile);
    }

    internal bool TryGetNameStyle(int clientId, out PlayerProfile profile) =>
        Official.TryGet(clientId, out profile) || Active && _profiles.TryGetValue(clientId, out profile);

    internal void Update()
    {
        if (Time.unscaledTime < _nextUpdate)
        {
            return;
        }

        _nextUpdate = Time.unscaledTime + 0.25f;
        _noticeProfiles = default;

        foreach (IntPtr key in _playerProfiles.Where(pair => !pair.Value.Player).Select(pair => pair.Key).ToArray())
        {
            _playerProfiles.Remove(key);
        }

        NetBootstrap bootstrap = NetBootstrap.Current;
        NetworkManager manager = bootstrap ? bootstrap.Network : null;
        SetConnection(manager);
        SyncTransportMtu();
        Official.Update(manager);

        int clientId = _localId;

        if (clientId < 0 || _session.IsNullFrame && !Ready)
        {
            return;
        }

        if (manager.ServerManager.Started)
        {
            foreach (int id in _serverProfiles.Keys.ToArray())
            {
                if (!manager.ServerManager.Clients.TryGetValue(id, out var current)
                    || current.Pointer != _serverProfiles[id].Connection)
                {
                    _serverProfiles.Remove(id);
                    _lastSubmission.Remove(id);
                    _forcedNames.Remove(id);
                    Send(new ProfilePacket(1, ProfilePacketKind.Remove, [new ProfileEntry(id, null)]));
                }
            }
        }

        PlayerProfile local = Submitted();

        if (Time.unscaledTime >= _nextSubmit &&
            (!_profiles.TryGetValue(clientId, out var confirmed) ||
            !local.Matches(confirmed)))
        {
            _nextSubmit = Time.unscaledTime + 2f;
            _sentNames[local.Nickname] = Time.unscaledTime;
            Send(ProfilePacket.Update(clientId, local), toServer: true);
        }
    }

    private PlayerProfile Submitted()
    {
        if (UI.PrivateRelayMenu.Enabled)
        {
            return Local.With(DefaultName);
        }

        if (!_session.IsNullFrame)
        {
            return Local.With(DefaultName);
        }

        return Local.With(_nicknameOverride ?? (string.IsNullOrWhiteSpace(Local.Nickname)
            ? DefaultName
            : Local.Nickname));
    }

    private void SetConnection(NetworkManager manager)
    {
        if (manager && manager != _manager)
        {
            _protocolAvailable = !manager.ClientManager._broadcastHandlers.ContainsKey(FrameworkMessage.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(FrameworkMessage.BroadcastId) &&
                !manager.ClientManager._broadcastHandlers.ContainsKey(ProfilePacket.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(ProfilePacket.BroadcastId) &&
                !manager.ClientManager._broadcastHandlers.ContainsKey(RoundSignal.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(RoundSignal.BroadcastId) &&
                !manager.ClientManager._broadcastHandlers.ContainsKey(ServerMessage.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(ServerMessage.BroadcastId) &&
                !manager.ClientManager._broadcastHandlers.ContainsKey(SandboxMessage.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(SandboxMessage.BroadcastId) &&
                !manager.ClientManager._broadcastHandlers.ContainsKey(HatPacket.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(HatPacket.BroadcastId) &&
                !manager.ClientManager._broadcastHandlers.ContainsKey(ContentMessage.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(ContentMessage.BroadcastId) &&
                !manager.ClientManager._broadcastHandlers.ContainsKey(VoicePacket.BroadcastId) &&
                !manager.ServerManager._broadcastHandlers.ContainsKey(VoicePacket.BroadcastId);

            if (!_protocolAvailable)
            {
                _logger.Error("Player profile message identifier is already registered by another component.");
            }
        }

        NetworkConnection connection = manager ? manager.ClientManager.Connection : null;
        string roomId = Active ? _session.Relay.CurrentRoom.Id : null;

        int clientId = roomId != null &&
            manager &&
            manager.ClientManager.Started &&
            connection != null &&
            connection.IsAuthenticated
            ? connection.ClientId : -1;

        if (roomId != _roomId || (_localId >= 0 && clientId != _localId) || manager != _manager)
        {
            _profiles.Clear();
            _serverProfiles.Clear();
            _playerProfiles.Clear();
            _lastSubmission.Clear();
            _forcedNames.Clear();
            _chatProfiles.Clear();
            _sentNames.Clear();
            _nicknameOverride = null;
            _nextSubmit = 0f;
        }

        _manager = manager;
        _roomId = roomId;
        _localId = clientId;
    }

    private void Send(ProfilePacket packet, NetworkConnection target = null, bool toServer = false)
        => SendPacket(ProfilePacket.BroadcastId, packet.Serialize(), target, toServer);

    internal void Synchronize()
    {
        if (Active && _manager && _manager.ServerManager.Started)
        {
            Send(
                new ProfilePacket(
                    1,
                    ProfilePacketKind.Snapshot,
                    _serverProfiles
                    .Where(pair => _manager.ServerManager.Clients.TryGetValue(pair.Key, out var connection) &&
                    connection.IsAuthenticated && connection.Pointer == pair.Value.Connection)
                    .Select(pair => new ProfileEntry(pair.Key, pair.Value.Profile)).ToArray()));
        }
    }

    internal void SendFramework(FrameworkMessage message, NetworkConnection target = null)
    {
        SendPacket(FrameworkMessage.BroadcastId, JsonSerializer.Serialize(message), target, target == null);
    }

    internal void SendRoundSignal(RoundSignal signal, NetworkConnection target = null)
    {
        SendPacket(RoundSignal.BroadcastId, JsonSerializer.Serialize(signal), target, target == null);
    }

    internal void SendServerMessage(ServerMessage message, NetworkConnection target = null, bool toServer = false)
    {
        SendPacket(ServerMessage.BroadcastId, JsonSerializer.Serialize(message), target, toServer);
    }

    internal int PacketRoom
    {
        get
        {
            if (_mtu == 0 && _session.Relay)
            {
                try
                {
                    _mtu = Math.Clamp(_session.Relay.GetMTU((byte)Channel.Reliable), 512, 1200);
                }
                catch (Il2CppInterop.Runtime.Il2CppException)
                {
                    _mtu = 1000;
                }
            }

            return (_mtu == 0 ? 1000 : _mtu) - 64;
        }
    }

    internal void SendContent(ContentMessage message, NetworkConnection target = null, bool toServer = false)
    {
        SendPacket(ContentMessage.BroadcastId, message.Serialize(), target, toServer);
    }

    internal void SendVoice(VoicePacket packet, NetworkConnection target = null, bool toServer = false)
        => SendPacket(VoicePacket.BroadcastId, packet.Serialize(), target, toServer, Channel.Unreliable);

    internal void SendHats(HatPacket packet, NetworkConnection target = null, bool toServer = false)
    {
        SendPacket(HatPacket.BroadcastId, JsonSerializer.Serialize(packet), target, toServer);
    }

    internal void SendSandbox(
        SandboxMessage message,
        NetworkConnection target = null,
        bool toServer = false,
        Channel channel = Channel.Reliable)
        => SendSandboxJson(SandboxMessage.Serialize(message), target, toServer, channel);

    internal void SendSandboxJson(
        string json,
        NetworkConnection target = null,
        bool toServer = false,
        Channel channel = Channel.Reliable)
    {
        if (!_session.IsNullFrame && (!SandboxMessage.TryParse(json, out var message) || !message.AllowsOfficial))
        {
            return;
        }

        SendPacket(SandboxMessage.BroadcastId, json, target, toServer, channel);
    }

    internal void ForceNickname(int id, string name)
    {
        if (name == null)
        {
            _forcedNames.Remove(id);
        }
        else if (_session.Relay && _session.Relay.TryGetPlayerIdentity(id, out var identity))
        {
            _forcedNames[id] = (identity.Username, PlayerProfile.Normalize(
                name,
                "#FFFFFF").Nickname, Time.unscaledTime);
        }

        if (!_serverProfiles.TryGetValue(id, out var profile) || name == null)
        {
            return;
        }

        _serverProfiles[id] = (profile.Connection, profile.Profile.With(name));
        RememberPlayers();
        Synchronize();
    }

    private static void Write(PooledWriter body, PooledWriter writer, ushort messageId, string json)
    {
        body.WriteString(json);
        writer.WritePacketIdUnpacked(PacketId.Broadcast);
        writer.WriteUInt16(messageId);
        writer.WriteInt32(body.Length);
        writer.WriteArraySegment(body.GetArraySegment());
    }

    private int SplitPadding(int length, Channel channel) =>
        PacketSplit.Padding(length, PacketRoom + 56, SplitSize(channel), channel == Channel.Reliable);

    private void SyncTransportMtu()
    {
        if (!_manager || !_session.Relay || _session.Relay.OfflineMode || Time.unscaledTime < _nextMtuSync)
        {
            return;
        }

        _nextMtuSync = Time.unscaledTime + 0.2f;
        try
        {
            var transport = _manager.TransportManager;
            var sizes = transport ? transport._lowestMtus : null;
            if (sizes == null || sizes.Length == 0)
            {
                return;
            }

            int lowest = int.MaxValue;
            for (int channel = 0; channel < sizes.Length; channel++)
            {
                int size = _session.Relay.GetMTU((byte)channel);
                if (size >= 256 && sizes[channel] != size)
                {
                    sizes[channel] = size;
                }

                lowest = Math.Min(lowest, sizes[channel]);
            }

            if (transport._lowestMtu != lowest)
            {
                transport._lowestMtu = lowest;
            }

            _mtu = Math.Clamp(sizes[(int)Channel.Reliable], 512, 1200);
        }
        catch (Il2CppInterop.Runtime.Il2CppException)
        {
        }
    }

    private int SplitSize(Channel channel)
    {
        try
        {
            var sizes = _manager.TransportManager._lowestMtus;
            if (sizes != null && (int)channel < sizes.Length && sizes[(int)channel] > 0)
            {
                return Math.Min(sizes[(int)channel], 65536);
            }
        }
        catch (Il2CppInterop.Runtime.Il2CppException)
        {
        }

        return 1200;
    }

    private void SendPacket(
        ushort messageId,
        string json,
        NetworkConnection target,
        bool toServer,
        Channel channel = Channel.Reliable)
    {
        if (!_manager || !Active)
        {
            return;
        }

        if (!_session.IsNullFrame && messageId is FrameworkMessage.BroadcastId or ContentMessage.BroadcastId)
        {
            return;
        }

        PooledWriter body = WriterPool.Retrieve();
        PooledWriter writer = WriterPool.Retrieve();

        try
        {
            SyncTransportMtu();
            Write(body, writer, messageId, json);
            int unsplit = SplitPadding(writer.Length, channel);
            if (unsplit > 0)
            {
                writer.Store();
                body.Store();
                body = WriterPool.Retrieve();
                writer = WriterPool.Retrieve();
                Write(body, writer, messageId, json + new string(' ', unsplit));
            }

            if (toServer)
            {
                _manager.TransportManager.SendToServer((byte)channel, writer.GetArraySegment(), DataOrderType.Default);
            }
            else if (target != null)
            {
                _manager.TransportManager.SendToClient(
                    (byte)channel,
                    writer.GetArraySegment(),
                    target,
                    DataOrderType.Default);
            }
            else
            {
                foreach (NetworkConnection client in _manager.ServerManager.Clients.Values)
                {
                    if (!client.IsAuthenticated || !_session.IsNullFrame && !Allows(client))
                    {
                        continue;
                    }

                    _manager.TransportManager.SendToClient(
                        (byte)channel,
                        writer.GetArraySegment(),
                        client,
                        DataOrderType.Default);
                }
            }
        }
        finally
        {
            writer.Store();
            body.Store();
        }
    }

    private static bool Read(PooledReader reader, out ProfilePacket packet)
    {
        packet = null;

        if (!ReadJson(reader, ProfilePacket.BroadcastId, ProfilePacket.MaxBytes, out var json))
        {
            return false;
        }

        ProfilePacket.TryParse(json, out packet);

        return true;
    }

    private static bool ReadJson(PooledReader reader, ushort messageId, int maxBytes, out string json)
    {
        json = null;
        var buffer = reader?._buffer;
        if (buffer == null || reader.Position < 0 || reader.Remaining < 2 ||
            reader.Position > buffer.Length - reader.Remaining)
        {
            return false;
        }

        int position = reader.Position;
        ReadOnlySpan<byte> data = buffer.AsSpan().Slice(position, reader.Remaining);
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(data) != messageId)
        {
            return false;
        }

        if (RpcPacket.TryJsonBroadcast(data, messageId, maxBytes, out int consumed, out json))
        {
            reader.Position = position + consumed;
        }
        else
        {
            Server.AntiCheat.InvalidOwnBroadcast(reader);
            reader.Skip(Math.Max(0, reader.Remaining));
        }

        return true;
    }

    private bool ReadMessages(PooledReader reader, Channel channel, NetworkConnection connection, bool fromHost)
    {
        if (!Active)
        {
            return false;
        }

        bool reliable = channel == Channel.Reliable;
        bool authenticated = fromHost || connection != null && connection.IsAuthenticated;

        if (reliable
            && ReadJson(reader, FrameworkMessage.BroadcastId, FrameworkMessage.MaxBytes, out string frameworkJson))
        {
            if (_session.IsNullFrame && authenticated && FrameworkMessage.TryParse(frameworkJson, out var framework))
            {
                Dispatch(fromHost, connection, framework, FrameworkReceivedFromHost, FrameworkReceived);
            }

            return true;
        }

        if (reliable && ReadJson(reader, ContentMessage.BroadcastId, ContentMessage.MaxBytes, out string contentJson))
        {
            if (_session.IsNullFrame && authenticated && ContentMessage.TryParse(contentJson, out var content))
            {
                Dispatch(fromHost, connection, content, ContentReceivedFromHost, ContentReceived);
            }

            return true;
        }

        bool allowed = fromHost ? Ready : Allows(connection);

        if (ReadJson(reader, VoicePacket.BroadcastId, VoicePacket.MaxBytes, out string voiceJson))
        {
            if (allowed && VoicePacket.TryParse(voiceJson, out var voice))
            {
                Dispatch(fromHost, connection, voice, VoiceReceivedFromHost, VoiceReceived);
            }

            return true;
        }

        if (ReadJson(reader, SandboxMessage.BroadcastId, SandboxMessage.MaxBytes, out string sandboxJson))
        {
            if (allowed
                && SandboxMessage.TryParse(sandboxJson, out var sandbox)
                && (_session.IsNullFrame || sandbox.AllowsOfficial)
                && sandbox.AllowsChannel(fromHost, reliable))
            {
                Dispatch(fromHost, connection, sandbox, SandboxReceivedFromHost, SandboxReceived);
            }

            return true;
        }

        if (!reliable)
        {
            return false;
        }

        if (ReadJson(reader, HatPacket.BroadcastId, HatPacket.MaxBytes, out string hatsJson))
        {
            if (allowed && HatPacket.TryParse(hatsJson, out var hats))
            {
                Dispatch(fromHost, connection, hats, HatsReceivedFromHost, HatsReceived);
            }

            return true;
        }

        if (ReadJson(reader, ServerMessage.BroadcastId, ServerMessage.MaxBytes, out string controlJson))
        {
            if (allowed && ServerMessage.TryParse(controlJson, out var message))
            {
                Dispatch(fromHost, connection, message, ServerMessageReceivedFromHost, ServerMessageReceived);
            }

            return true;
        }

        if (ReadJson(reader, RoundSignal.BroadcastId, RoundSignal.MaxBytes, out string signalJson))
        {
            if (authenticated && RoundSignal.TryParse(signalJson, out var signal))
            {
                Dispatch(fromHost, connection, signal, RoundSignalReceivedFromServer, RoundSignalReceived);
            }

            return true;
        }

        return false;
    }

    private static void Dispatch<T>(
        bool fromHost,
        NetworkConnection connection,
        T message,
        Action<T> fromHostHandler,
        Action<NetworkConnection, T> fromClientHandler)
    {
        if (fromHost)
        {
            fromHostHandler?.Invoke(message);
        }
        else
        {
            fromClientHandler?.Invoke(connection, message);
        }
    }

    internal static bool BeforeServerBroadcast(
        ServerManager __instance,
        PooledReader reader,
        NetworkConnection conn,
        Channel channel)
    {
        PlayerProfiles instance = _instance;
        if (instance.ReadMessages(reader, channel, conn, fromHost: false))
        {
            return false;
        }

        if (channel != Channel.Reliable || !instance.Active || !Read(reader, out var packet))
        {
            return true;
        }

        if (packet == null ||
            conn == null ||
            !conn.IsAuthenticated ||
            instance._session.IsNullFrame && !instance.Allows(conn) ||
            packet.Kind != ProfilePacketKind.Profile)
        {
            return false;
        }

        int id = conn.ClientId;
        if (instance._lastSubmission.TryGetValue(id, out var last) && Time.unscaledTime - last < 0.5f)
        {
            return false;
        }

        instance.SetConnection(__instance.NetworkManager);
        instance._lastSubmission[id] = Time.unscaledTime;
        PlayerProfile profile = packet.Players[0].Profile;

        if (!instance._session.IsNullFrame)
        {
            if (!instance._session.Relay.TryGetPlayerIdentity(id, out var account) || account == null)
            {
                return false;
            }

            profile = profile.With(account.Username);
        }

        if (UI.PrivateRelayMenu.Enabled)
        {
            string confirmedName = NullRelay.Client.PlayerHandshake.Name(id);
            if (confirmedName == null)
            {
                return false;
            }

            profile = profile.With(confirmedName);
        }

        if (!UI.PrivateRelayMenu.Enabled
            && instance._session.IsNullFrame
            && instance._forcedNames.TryGetValue(id, out var forced))
        {
            if (instance._session.Relay.TryGetPlayerIdentity(
                id,
                out var identity) && identity.Username == forced.Account &&
                Time.unscaledTime - forced.At < 5f)
            {
                profile = profile.With(forced.Nickname);
            }
            else
            {
                instance._forcedNames.Remove(id);
            }
        }

        instance._serverProfiles[id] = (conn.Pointer, profile);
        instance.RememberPlayers();
        instance.Send(
            new ProfilePacket(
                1,
                ProfilePacketKind.Snapshot,
                instance._serverProfiles.Where(pair => __instance.Clients.TryGetValue(pair.Key, out var current) &&
                    current.Pointer == pair.Value.Connection)
                .Select(pair => new ProfileEntry(pair.Key, pair.Value.Profile)).ToArray()),
            conn);

        instance.Send(ProfilePacket.Update(id, profile));
        instance._logger.Debug($"Player profile accepted. Client: {id}; Nickname: {profile.Nickname}; Color: {profile.ColorHex}.");

        return false;
    }

    internal static bool BeforeClientBroadcast(ClientManager __instance, PooledReader reader, Channel channel)
    {
        PlayerProfiles instance = _instance;
        if (instance.ReadMessages(reader, channel, null, fromHost: true))
        {
            return false;
        }

        if (channel != Channel.Reliable || !instance.Active || !Read(reader, out var packet))
        {
            return true;
        }

        if (packet == null || instance._session.IsNullFrame && !instance.Ready)
        {
            return false;
        }

        instance.SetConnection(__instance.NetworkManager);

        PlayerProfile previous = instance._profiles.GetValueOrDefault(instance._localId);
        if (packet.Kind == ProfilePacketKind.Snapshot)
        {
            instance._profiles.Clear();
        }

        foreach (ProfileEntry entry in packet.Players)
        {
            if (packet.Kind == ProfilePacketKind.Remove)
            {
                instance._profiles.Remove(entry.ClientId);
            }
            else
            {
                if (!instance._session.IsNullFrame)
                {
                    instance._profiles[entry.ClientId] =
                        instance._session.Relay.TryGetPlayerIdentity(entry.ClientId, out var account) && account != null
                            ? entry.Profile.With(account.Username)
                            : entry.Profile;
                }
                else
                {
                    instance._profiles[entry.ClientId] = UI.PrivateRelayMenu.Enabled
                        ? entry.Profile.With(NullRelay.Client.PlayerHandshake.Name(entry.ClientId) ?? "Player")
                        : entry.Profile;
                }
            }
        }

        instance.RememberPlayers();
        if (instance._session.IsNullFrame && packet.Kind != ProfilePacketKind.Remove && instance._profiles.TryGetValue(
            instance._localId,
            out var mine) &&
            mine.Nickname != instance.Submitted().Nickname &&
            !(instance._sentNames.TryGetValue(mine.Nickname, out var sentAt) && Time.unscaledTime - sentAt < 3f))
        {
            instance._nicknameOverride = mine.Nickname;
        }

        if (instance._profiles.TryGetValue(instance._localId, out var local) && !local.Matches(previous))
        {
            instance._logger.Debug($"Player profile synchronized. Client: {instance._localId}; Nickname: {local.Nickname}; Color: {local.ColorHex}.");
        }

        return false;
    }

    internal static void AfterPlayerName(PlayerInfo __instance, ref string __result)
    {
        if (!_instance._session.IsNullFrame)
        {
            return;
        }

        if (!_instance.TryPlayerProfile(__instance, out var profile))
        {
            return;
        }

        __result = profile.Nickname;
    }

    internal static void AfterNoticeName(ref string __result)
    {
        PlayerProfiles profiles = _instance;
        if (!profiles.Active || !profiles._session.IsNullFrame)
        {
            return;
        }

        PlayerProfile profile = profiles.Local;
        if (!string.IsNullOrWhiteSpace(profile.Nickname))
        {
            __result = profile.Nickname;
        }
    }

    internal static NoticeName NoticeProfile(string name)
    {
        PlayerProfiles profiles = _instance;
        if (string.IsNullOrEmpty(name) || profiles == null || !(profiles.Active || profiles.Official.Active))
        {
            return null;
        }

        string room = profiles._session.Relay.CurrentRoom.Id;
        if (profiles._departedRoom != room)
        {
            profiles._departedRoom = room;
            profiles._departedNotices.Clear();
        }

        if (profiles._noticeProfiles.Profiles == null || profiles._noticeProfiles.Room != room)
        {
            Dictionary<string, NoticeName> current = profiles.CollectNoticeProfiles();
            foreach (var pair in current.Where(pair => pair.Value != null))
            {
                profiles._departedNotices[pair.Key] = pair.Value;
            }

            if (profiles._departedNotices.Count > 512)
            {
                profiles._departedNotices.Clear();
            }

            foreach (var pair in profiles._departedNotices)
            {
                current.TryAdd(pair.Key, pair.Value);
            }

            profiles._noticeProfiles = (room, current);
        }

        return profiles._noticeProfiles.Profiles.GetValueOrDefault(name);
    }

    private Dictionary<string, NoticeName> CollectNoticeProfiles()
    {
        Dictionary<string, NoticeName> names = new(StringComparer.Ordinal);
        var roster = PlayerInfo.InRoom;
        if (roster == null)
        {
            return names;
        }

        void Add(string name, NoticeName notice)
        {
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            if (!names.TryAdd(name, notice))
            {
                names[name] = null;
            }
        }

        int count = roster.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<PlayerInfo>>().Count;
        for (int index = 0; index < count; index++)
        {
            PlayerInfo player = roster[index];
            if (!player || !player.IsClientInitialized)
            {
                continue;
            }

            TryGetNameStyle(player.ClientId, out var profile);
            NoticeName notice = profile == null ? null : new NoticeName(profile, RoleTags.Prefix(player.ClientId));
            string name = player.Nickname?.Replace("<", "");
            Add(name, notice);
            if (profile != null && profile.Nickname != name)
            {
                Add(profile.Nickname, notice);
            }
        }

        return names;
    }

    private void RememberPlayers()
    {
        foreach (IntPtr key in _playerProfiles.Keys.ToArray())
        {
            PlayerInfo player = _playerProfiles[key].Player;
            if (player && TryGetNameStyle(player.ClientId, out var profile))
            {
                _playerProfiles[key] = (player, profile);
            }
            else
            {
                _playerProfiles.Remove(key);
            }
        }
    }

    private bool TryPlayerProfile(PlayerInfo player, out PlayerProfile profile)
    {
        profile = null;

        if (Active && _playerProfiles.TryGetValue(player.Pointer, out var cached))
        {
            profile = cached.Profile;
            return true;
        }

        if (!TryGetNameStyle(player.ClientId, out profile))
        {
            return false;
        }

        _playerProfiles[player.Pointer] = (player, profile);

        return true;
    }

    internal static void AfterPlayerStarted(PlayerInfo __instance)
    {
        if (!_instance.TryGetNameStyle(__instance.ClientId, out var profile))
        {
            return;
        }

        _instance._playerProfiles[__instance.Pointer] = (__instance, profile);
    }

    internal static void AfterPlayerColor(PlayerInfo __instance, ref Color __result)
    {
        if (!_instance.TryPlayerProfile(__instance, out var profile))
        {
            return;
        }

        ColorUtility.TryParseHtmlString(profile.CurrentColor, out __result);
    }

    internal static void AfterHasPlayerColor(PlayerInfo __instance, ref bool __result)
    {
        if (_instance.TryPlayerProfile(__instance, out _))
        {
            __result = true;
        }
    }

    internal static string LiveChatName(string name) =>
        name != null
            && _instance._chatProfiles.TryGetValue(name, out var sender) ? sender.Tag + sender.Profile.RichName : name;

    internal static string ChatColor(string name) =>
        name != null
            && _instance._chatProfiles.TryGetValue(name, out var sender) ? sender.Profile.ChatColor : "#FFFFFF";

    private static IntPtr _healthOwner;
    private static UnityEngine.UI.Text _healthName;

    internal static void AfterHealthUpdate(PlayerDamage damage)
    {
        if (!damage || !damage.IsOwner || !_instance.TryGet(damage.OwnerId, out var profile))
        {
            return;
        }

        if (_healthOwner != damage.Pointer || !_healthName)
        {
            _healthOwner = damage.Pointer;
            _healthName = damage.HealthBar ? damage.HealthBar.parent?.Find("Name")?.GetComponent<UnityEngine.UI.Text>() : null;
        }

        if (!_healthName)
        {
            return;
        }

        string rich = profile.RichName;
        if (_healthName.text != rich)
        {
            _healthName.supportRichText = true;
            _healthName.text = rich;
        }
    }

    internal static int ChatSender { get; set; } = -1;

    internal static void BeforeChatLine(ref string sender)
    {
        if (ChatSender < 0 || sender == null || !_instance.TryGet(ChatSender, out var profile))
        {
            return;
        }

        string name = sender.Trim().TrimEnd(':').Trim();
        int at = name.Length > 0 ? sender.IndexOf(name, StringComparison.Ordinal) : -1;
        if (at < 0)
        {
            return;
        }

        string rich = profile.RichName;
        if (_instance._chatProfiles.Count >= 1024)
        {
            _instance._chatProfiles.Clear();
        }

        _instance._chatProfiles[rich] = (profile, RoleTags.Prefix(ChatSender));
        sender = sender[..at] + rich + sender[(at + name.Length)..];
    }

    internal static void BeforeChatLabel(
        ref string __0,
        GUIStyle __1,
        out (bool Active, bool RichText, Color Color) __state)
    {
        __state = default;
        if (__0 == null || __0.Length < 4 || !__0.StartsWith("  ", StringComparison.Ordinal) ||
            !__0.EndsWith(": ", StringComparison.Ordinal) || !(_instance.Active
                || _instance.Official.Active) || __1 == null)
        {
            return;
        }

        MultiplayerChat chat = MultiplayerChat.Current;
        if (!chat ||
            chat.NameStyle == null ||
            __1.Pointer != chat.NameStyle.Pointer ||
            !_instance._chatProfiles.TryGetValue(__0[2..^2], out var sender))
        {
            return;
        }

        __0 = "  " + sender.Tag + sender.Profile.RichName + ": ";
        __state = (true, __1.richText, GUI.color);
        __1.richText = true;
        GUI.color = Color.white;
    }

    internal static void AfterChatLabel(GUIStyle __1, (bool Active, bool RichText, Color Color) __state)
    {
        if (!__state.Active)
        {
            return;
        }

        __1.richText = __state.RichText;
        GUI.color = __state.Color;
    }

    internal static void BeforeNameLabel(
        ref string name,
        GUIStyle style,
        out (bool Active, bool RichText, Color Color, Color Content) state)
    {
        state = default;
        if (_drawingProfile == null || name != _drawingName || style == null)
        {
            return;
        }

        Color content = GUI.contentColor;
        if (content.r == 0f && content.g == 0f && content.b == 0f)
        {
            if (_drawingOutline.Length > 0)
            {
                state = (true, style.richText, GUI.color, content);
                name = _drawingOutline + name;
                style.richText = true;
            }

            return;
        }

        state = (true, style.richText, GUI.color, content);
        name = _drawingTag + _drawingProfile.RichName;
        style.richText = true;
        GUI.color = Color.white;
        GUI.contentColor = Color.white;
    }

    internal static void AfterNameLabel(GUIStyle style, (bool Active, bool RichText, Color Color, Color Content) state)
    {
        if (!state.Active)
        {
            return;
        }

        style.richText = state.RichText;
        GUI.color = state.Color;
        GUI.contentColor = state.Content;
    }

    internal static void SnapNameLabel(ref Rect area, string text)
    {
        if (_snapName == null || text != _snapName)
        {
            return;
        }

        Color content = GUI.contentColor;
        if (content.r == 0f && content.g == 0f && content.b == 0f)
        {
            float offset = OFCAPKHLKGB.POGNJBAHFPL(1f);
            float step = Mathf.Max(1f, Mathf.Round(offset));
            _snapMain = new Vector2(Mathf.Round(area.x + offset), Mathf.Round(area.y - offset));
            _snapShadow = true;
            area.x = _snapMain.x - step;
            area.y = _snapMain.y + step;
            return;
        }

        if (_snapShadow)
        {
            _snapShadow = false;
            area.x = _snapMain.x;
            area.y = _snapMain.y;
            return;
        }

        area.x = Mathf.Round(area.x);
        area.y = Mathf.Round(area.y);
    }

    internal static void AfterDrawName()
    {
        _drawingProfile = null;
        _drawingName = null;
        _drawingTag = "";
        _drawingOutline = "";
        _snapName = null;
        _snapShadow = false;
    }

    internal static void BeforeDrawName(DrawPlayerName label)
    {
        AfterDrawName();
        PlayerNetworkController controller = label.Player;
        if (!controller || !_instance.TryGetNameStyle(controller.OwnerId, out var profile))
        {
            _snapName = label.DisplayName;
            return;
        }

        if (_instance._session.IsNullFrame)
        {
            label.DisplayName = profile.Nickname;
            controller.DisplayName = profile.Nickname;
        }

        _drawingName = label.DisplayName;
        _snapName = _drawingName;
        if (string.IsNullOrEmpty(_drawingName))
        {
            return;
        }

        _drawingProfile = _drawingName == profile.Nickname ? profile : profile.With(_drawingName);
        _drawingTag = RoleTags.Prefix(controller.OwnerId);
        _drawingOutline = RoleTags.OutlinePrefix(controller.OwnerId);
    }
}
