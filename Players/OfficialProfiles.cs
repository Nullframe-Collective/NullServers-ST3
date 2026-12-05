using Il2Cpp;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Relay;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Players;

internal sealed class OfficialProfiles
{
    private sealed class AppearancePeer(PlayerInfo player)
    {
        internal PlayerInfo Player { get; } = player;
        internal AppearanceStyle.Reader Reader { get; } = new();
        internal PlayerProfile Profile { get; set; }
    }

    private static OfficialProfiles _instance;
    private readonly RelaySession _session;
    private readonly PlayerProfiles _profiles;
    private readonly Dictionary<int, (string Account, PlayerProfile Profile)> _received = new();
    private readonly Dictionary<int, float> _lastReceived = new();
    private readonly HashSet<int> _sent = new();
    private readonly Dictionary<int, AppearancePeer> _appearancePeers = new();
    private SyncCustomization _appearanceOwner;
    private PlayerProfile _appearanceProfile;
    private ulong[] _appearanceFrames;
    private int _appearanceFrame;
    private int _appearanceRoster;
    private float _appearanceAt;
    private RelayTransport _relay;
    private string _roomId;
    private string _style;
    private float _sendAt;
    private float _refreshAt;
    private float _rosterAt;

    internal bool Active => !_session.IsNullFrame && !_session.IsSwitching && _session.Relay &&
        !_session.Relay.OfflineMode && _session.Relay.CurrentRoom != null;

    internal OfficialProfiles(RelaySession session, PlayerProfiles profiles)
    {
        _instance = this;
        _session = session;
        _profiles = profiles;
    }

    internal bool TryGet(int id, out PlayerProfile profile)
    {
        profile = null;
        if (!Active)
        {
            return false;
        }

        ObserveRoom();
        RelayTransport relay = _session.Relay;
        if (id == relay._relay.LocalPlayerId && !string.IsNullOrEmpty(relay.LocalIdentity?.Username))
        {
            profile = _profiles.Local.With(relay.LocalIdentity.Username);
            return true;
        }

        if (!_profiles.Ready && _appearancePeers.TryGetValue(id, out var peer) && peer.Player &&
            peer.Player.IsClientInitialized && peer.Profile != null)
        {
            profile = peer.Profile;
            return true;
        }

        if (!_received.TryGetValue(id, out var entry) || !relay.TryGetPlayerIdentity(id, out var identity) ||
            entry.Account != identity?.Username)
        {
            return false;
        }

        profile = entry.Profile;
        return true;
    }

    private void ObserveRoom()
    {
        RelayTransport relay = Active ? _session.Relay : null;
        string room = relay ? relay.CurrentRoom.Id : null;
        if (_roomId == room && _relay == relay)
        {
            return;
        }

        _received.Clear();
        _lastReceived.Clear();
        _sent.Clear();
        _appearancePeers.Clear();
        _appearanceOwner = null;
        _appearanceProfile = null;
        _appearanceFrames = null;
        _appearanceFrame = _appearanceRoster = 0;
        _appearanceAt = 0f;
        _style = null;
        _sendAt = _refreshAt = _rosterAt = 0f;
        _roomId = room;
        _relay = relay;
    }

    internal void Update(NetworkManager manager)
    {
        ObserveRoom();
        if (_roomId == null || !manager || !manager.ClientManager.Started || Time.unscaledTime < _sendAt)
        {
            return;
        }

        _sendAt = Time.unscaledTime + 0.5f;
        if (Time.unscaledTime >= _rosterAt && _relay.IsConnectedToRelay)
        {
            _rosterAt = Time.unscaledTime + 10f;
            _relay.RequestRoomPlayers();
        }

        NicknameStyle style = NicknameStyle.From(_profiles.Local);
        string serialized = System.Text.Json.JsonSerializer.Serialize(style);

        if (_style != serialized || Time.unscaledTime >= _refreshAt)
        {
            _style = serialized;
            _sent.Clear();
            _refreshAt = Time.unscaledTime + 15f;
        }

        RelayTransport relay = _session.Relay;
        foreach (int id in _received.Keys.Where(id => !relay.TryGetPlayerIdentity(
            id,
            out var identity) || identity == null ||
            identity.Username != _received[id].Account).ToArray())
        {
            _received.Remove(id);
            _lastReceived.Remove(id);
            _sent.Remove(id);
        }

        byte[] data = style.Encode((ushort)PacketId.Broadcast, manager.TimeManager.Tick);
        if (data.Length == 0)
        {
            return;
        }

        Il2CppStructArray<byte> bytes = data;

        HashSet<int> recipients = new() { 0 };
        foreach (int id in relay._relay._roomPlayers.Keys)
        {
            recipients.Add(id);
        }

        if (manager.ServerManager.Started)
        {
            foreach (int id in manager.ServerManager.Clients.Keys)
            {
                recipients.Add(id);
            }
        }

        _sent.RemoveWhere(id => !recipients.Contains(id));
        foreach (int id in recipients)
        {
            if (id == relay._relay.LocalPlayerId || !_sent.Add(id))
            {
                continue;
            }

            relay._relay.SendData(id, new Il2CppSystem.ArraySegment<byte>(bytes), (byte)Channel.Reliable);
        }
    }

    internal void UpdateAppearance(SyncCustomization local, IEnumerable<SyncCustomization> avatars)
    {
        if (!Active || _profiles.Ready)
        {
            return;
        }

        ObserveRoom();
        var roster = PlayerInfo.InRoom;
        if (roster == null)
        {
            return;
        }

        var players = new Dictionary<int, PlayerInfo>();
        int count = roster.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<PlayerInfo>>().Count;
        for (int index = 0; index < count; index++)
        {
            PlayerInfo player = roster[index];
            if (player && player.IsClientInitialized)
            {
                players[player.ClientId] = player;
            }
        }

        foreach (int id in _appearancePeers.Keys.Where(id => !players.TryGetValue(id, out var player) ||
            player != _appearancePeers[id].Player).ToArray())
        {
            _appearancePeers.Remove(id);
            _profiles.InvalidateOfficial(id);
        }

        foreach (SyncCustomization sync in avatars)
        {
            if (!sync || !sync.IsClientInitialized || sync.IsOwner || sync.FromLegacyReplay ||
                !players.TryGetValue(sync.OwnerId, out var player))
            {
                continue;
            }

            Vector3 color = sync.FurColor;
            if (!AppearanceStyle.TryFrame(color.x, color.y, color.z, out ulong frame))
            {
                continue;
            }

            int id = sync.OwnerId;
            if (!_appearancePeers.TryGetValue(id, out var peer))
            {
                _appearancePeers[id] = peer = new AppearancePeer(player);
            }

            NicknameStyle style = peer.Reader.Receive(frame);
            if (style == null)
            {
                continue;
            }

            PlayerProfile profile = style.Profile(player.Nickname);
            if (profile.Matches(peer.Profile))
            {
                continue;
            }

            peer.Profile = profile;
            _profiles.InvalidateOfficial(id);
        }

        PublishAppearance(local, players.Count);
    }

    private void PublishAppearance(SyncCustomization local, int playerCount)
    {
        if (!local || playerCount < 2)
        {
            return;
        }

        PlayerProfile profile = _profiles.Local;
        if (_appearanceOwner != local || _appearanceProfile != profile || _appearanceRoster != playerCount)
        {
            _appearanceOwner = local;
            _appearanceProfile = profile;
            _appearanceFrames = AppearanceStyle.Encode(NicknameStyle.From(profile));
            _appearanceRoster = playerCount;
            _appearanceFrame = 0;
            _appearanceAt = 0f;
        }

        if (Time.unscaledTime < _appearanceAt)
        {
            return;
        }

        Vector3 color = local.FurColor;
        var encoded = AppearanceStyle.Apply(_appearanceFrames[_appearanceFrame++], color.x, color.y, color.z);
        local.SendAppearance(local.HatId, new Vector3(encoded.Red, encoded.Green, encoded.Blue), local.SkinData ?? "");
        _appearanceAt = Time.unscaledTime + 0.6f;
        if (_appearanceFrame == _appearanceFrames.Length)
        {
            _appearanceFrame = 0;
            _appearanceAt += 12f;
        }
    }

    internal static bool BeforeData(RelayTransport relay, int sender, Il2CppSystem.ArraySegment<byte> payload)
    {
        if (!Voice.OfficialVoice.BeforeData(relay, sender, payload))
        {
            return false;
        }

        OfficialProfiles self = _instance;
        if (self == null || self._session.Relay != relay)
        {
            return true;
        }

        var array = payload.Array;
        if (array == null || payload.Offset < 0 || payload.Count < 0 || payload.Offset > array.Length - payload.Count)
        {
            return false;
        }

        if (payload.Count < 8)
        {
            return true;
        }

        byte[] header = NullRelay.Client.SegmentBytes.ToArray(payload, 0, 8);

        if (!NicknameStyle.Matches(header, (ushort)PacketId.Broadcast))
        {
            return true;
        }

        if (!self.Active)
        {
            return false;
        }

        self.ObserveRoom();
        if (payload.Count > NicknameStyle.MaxBytes + 13
            || !relay.TryGetPlayerIdentity(sender, out var identity)
            || identity == null)
        {
            return false;
        }

        if (self._lastReceived.TryGetValue(sender, out float last) && Time.unscaledTime - last < 0.25f)
        {
            return false;
        }

        self._lastReceived[sender] = Time.unscaledTime;

        byte[] data = NullRelay.Client.SegmentBytes.ToArray(payload);

        if (NicknameStyle.TryRead(data, (ushort)PacketId.Broadcast, out var style))
        {
            self._received[sender] = (identity.Username, style.Profile(identity.Username));
            self._profiles.InvalidateOfficial(sender);
        }

        return false;
    }
}
