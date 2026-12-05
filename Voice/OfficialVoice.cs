using System.Text;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Relay;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using NullServers.Network;
using NullServers.Players;
using UnityEngine;

namespace NullServers.Voice;

internal sealed class OfficialVoice
{
    private sealed class Peer
    {
        internal string Account;
        internal float Until;
        internal float HelloAt;
        internal bool Listening;
        internal readonly VoiceBudget Budget = new();
        internal readonly TrafficBudget Input = new(60, 120);
    }

    private const ushort AudioId = 0x4E57;
    private const ushort HelloId = 0x4E59;
    private static OfficialVoice _instance;
    private readonly RelaySession _session;
    private readonly PlayerProfiles _profiles;
    private readonly Dictionary<int, Peer> _peers = new();
    private string _room;
    private bool _enabled;
    private float _helloAt;
    private float _indicatorAt;

    internal bool Active => !_session.IsNullFrame && !_session.IsSwitching && !_profiles.Ready && _session.Relay &&
        !_session.Relay.OfflineMode && _session.Relay.CurrentRoom != null;

    internal OfficialVoice(RelaySession session, PlayerProfiles profiles)
    {
        _instance = this;
        _session = session;
        _profiles = profiles;
    }

    internal void Update(NetworkManager manager)
    {
        string room = Active ? _session.Relay.CurrentRoom.Id : null;
        if (_room != room)
        {
            _room = room;
            _peers.Clear();
            _helloAt = _indicatorAt = 0f;
        }

        if (room == null || !manager || !manager.ClientManager.Started)
        {
            return;
        }

        foreach (int id in _peers.Keys.ToArray())
        {
            if (!_session.Relay.TryGetPlayerIdentity(id, out var identity) || identity?.Username != _peers[id].Account)
            {
                _peers.Remove(id);
            }
        }

        if (Time.unscaledTime < _helloAt && _enabled == VoiceApi.Enabled)
        {
            return;
        }

        _enabled = VoiceApi.Enabled;
        _helloAt = Time.unscaledTime + 3f;
        byte[] data = Encode(HelloId, new VoicePacket(1, _enabled ? 0 : 2, -1, 0), manager);

        foreach (int id in Recipients(manager))
        {
            Send(id, data, Channel.Reliable);
        }
    }

    private IEnumerable<int> Recipients(NetworkManager manager)
    {
        HashSet<int> ids = new() { 0 };
        foreach (int id in _session.Relay._relay._roomPlayers.Keys)
        {
            ids.Add(id);
        }

        if (manager.ServerManager.Started)
        {
            foreach (int id in manager.ServerManager.Clients.Keys)
            {
                ids.Add(id);
            }
        }

        return ids.Where(id => id != VoiceApi.LocalId
            && _session.Relay.TryGetPlayerIdentity(id, out var identity)
            && identity != null);
    }

    private static byte[] Encode(ushort id, VoicePacket packet, NetworkManager manager) => PeerPacket.Encode(
        (ushort)PacketId.Broadcast, id, manager.TimeManager.Tick, Encoding.UTF8.GetBytes(packet.Serialize()), VoicePacket.MaxBytes);

    private void Send(int id, byte[] data, Channel channel)
    {
        if (data.Length == 0)
        {
            return;
        }

        Il2CppStructArray<byte> bytes = data;
        _session.Relay._relay.SendData(id, new Il2CppSystem.ArraySegment<byte>(bytes), (byte)channel);
    }

    internal void Audio(uint sequence, byte[] frame, NetworkManager manager)
    {
        if (!Active || frame?.Length != VoicePacket.AudioBytes)
        {
            return;
        }

        byte[] audio = Encode(AudioId, new VoicePacket(1, 1, -1, sequence, Convert.ToBase64String(frame)), manager);
        bool indicate = Time.unscaledTime >= _indicatorAt;

        if (indicate)
        {
            _indicatorAt = Time.unscaledTime + 0.2f;
        }

        byte[] indicator = indicate ? Encode(AudioId, new VoicePacket(1, 2, -1, sequence), manager) : null;
        foreach (var (id, peer) in _peers)
        {
            if (peer.Until < Time.unscaledTime)
            {
                continue;
            }

            bool audible = peer.Listening && VoiceApi.TryPosition(VoiceApi.LocalId, out var source) &&
                VoiceApi.TryPosition(
                    id,
                    out var receiver) && (source - receiver).sqrMagnitude <= VoiceApi.Distance * VoiceApi.Distance;
            if (audible)
            {
                Send(id, audio, Channel.Unreliable);
            }
            else if (indicate)
            {
                Send(id, indicator, Channel.Unreliable);
            }
        }
    }

    internal static bool BeforeData(RelayTransport relay, int sender, Il2CppSystem.ArraySegment<byte> payload)
    {
        OfficialVoice self = _instance;
        if (self == null || relay != self._session.Relay)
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

        bool hello = PeerPacket.Matches(header, (ushort)PacketId.Broadcast, HelloId);
        if (!hello && !PeerPacket.Matches(header, (ushort)PacketId.Broadcast, AudioId))
        {
            return true;
        }

        if (!self.Active)
        {
            return false;
        }

        if (payload.Count > VoicePacket.MaxBytes + 13 || sender == VoiceApi.LocalId ||
            !relay.TryGetPlayerIdentity(sender, out var identity) || identity == null)
        {
            return false;
        }

        if (!self._peers.TryGetValue(sender, out var peer) || peer.Account != identity.Username)
        {
            peer = new Peer { Account = identity.Username };
            self._peers[sender] = peer;
        }

        if (hello && Time.unscaledTime < peer.HelloAt || !hello && peer.Until < Time.unscaledTime)
        {
            return false;
        }

        if (hello)
        {
            peer.HelloAt = Time.unscaledTime + 0.5f;
        }
        else if (!peer.Input.Spend(1, Time.unscaledTime))
        {
            return false;
        }

        byte[] data = NullRelay.Client.SegmentBytes.ToArray(payload);

        if (!PeerPacket.TryRead(data, (ushort)PacketId.Broadcast, hello
            ? HelloId
            : AudioId, VoicePacket.MaxBytes, out int start) ||
            !VoicePacket.TryParse(Encoding.UTF8.GetString(data, start, data.Length - start), out var packet))
        {
            return false;
        }

        if (hello)
        {
            if (packet.Kind == 1)
            {
                return false;
            }

            peer.HelloAt = Time.unscaledTime + 0.5f;
            peer.Until = Time.unscaledTime + 10f;
            peer.Listening = packet.Kind == 0;
        }
        else if (packet.Kind != 0 && peer.Budget.Accept(packet.Sequence, Time.unscaledTime))
        {
            byte[] audio = packet.Kind == 1 && VoiceApi.Enabled ? Convert.FromBase64String(packet.Data) : null;
            if (!VoiceApi.TryPosition(sender, out var source) || !VoiceApi.TryPosition(
                VoiceApi.LocalId,
                out var receiver) ||
                (source - receiver).sqrMagnitude > VoiceApi.Distance * VoiceApi.Distance)
            {
                audio = null;
            }

            VoiceApi.Receive(sender, packet.Sequence, audio);
        }

        return false;
    }
}
