using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Relay;

namespace NullServers.Network;

internal sealed class OfficialTransport
{
    private string _address;
    private ushort _port;
    private string _key;
    private string _username;
    private string _password;
    private Transport _client;

    internal static OfficialTransport Capture(RelayTransport relay)
    {
        if (!relay)
        {
            return null;
        }

        return new OfficialTransport
        {
            _address = relay.RelayAddress,
            _port = relay.RelayPort,
            _key = relay.AuthenticationKey,
            _username = relay._username,
            _password = relay._password,
            _client = relay.ClientTransport
        };
    }

    internal void Restore(RelayTransport relay)
    {
        if (!relay)
        {
            return;
        }

        relay.RelayAddress = _address;
        relay.RelayPort = _port;
        relay.AuthenticationKey = _key;
        relay._username = _username;
        relay._password = _password;
        if (_client && relay.ClientTransport != _client)
        {
            relay.SetClientTransport(_client);
        }
    }
}
