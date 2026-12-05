using System.Collections;
using Il2Cpp;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Relay;
using MelonLoader;
using NullServers.Network;
using UnityEngine;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed class LegacyLobby
{
    private readonly RelaySession _session;
    private readonly MelonLogger.Instance _logger;
    private readonly Action<bool> _switchRoute;
    private readonly Func<string> _nickname;
    private MainMenu _menu;
    private Button _officialButton;
    private Button _nullFrameButton;
    private bool _switching;
    private bool _waitingForAccount;
    private bool _signingIn;
    private bool _accountRequired;
    private bool _pendingSignIn;

    internal LegacyLobby(MelonLogger.Instance logger, RelaySession session, Action<bool> switchRoute, Func<string> nickname)
    {
        _session = session;
        _logger = logger;
        _switchRoute = switchRoute;
        _nickname = nickname;
    }

    internal bool Active => _menu && _menu.gameObject.activeInHierarchy;

    private bool PanelActive => Active && _menu.ServerPanel && _menu.ServerPanel.activeInHierarchy;

    internal void ConfigureServerButtons(MainMenu menu)
    {
        _menu = menu;

        if (!menu.ServerPanel.activeInHierarchy)
        {
            return;
        }

        UpdaterV2 updater = menu.Updater;
        CheckForUpdatesManager manager = menu.UpdateManagerObject.GetComponent<CheckForUpdatesManager>();
        var labels = manager.ServerLabels;

        if (updater.Servers == null || updater.Servers.Count == 0 || labels.Length < 2)
        {
            _logger.Error("The server list or the built-in server buttons are unavailable.");
            return;
        }

        UpdaterV2.serverInfo source = updater.Servers[0];
        Il2CppSystem.Collections.Generic.List<UpdaterV2.serverInfo> servers = new();

        foreach (string name in new[] { "OFFICIAL SERVERS", "NULLFRAME SERVERS" })
        {
            servers.Add(new UpdaterV2.serverInfo
            {
                serverName = name,
                serverType = source.serverType,
                serverIP = source.serverIP,
                cloudRegion = source.cloudRegion
            });
        }

        updater.Servers = servers;
        manager.RefreshServers();

        for (int i = 0; i < labels.Length; i++)
        {
            labels[i].transform.parent.gameObject.SetActive(i < servers.Count);
            if (i < servers.Count)
            {
                labels[i].text = servers[i].serverName;
            }
        }

        _officialButton = labels[0].GetComponent<Button>();
        _nullFrameButton = labels[1].GetComponent<Button>();
        GameUi.OnClick(_officialButton, () => SelectServers(false));
        GameUi.OnClick(_nullFrameButton, () => SelectServers(true));
    }

    internal void Update()
    {
        if (_pendingSignIn && Active && !_session.IsSwitching && !_switching)
        {
            _pendingSignIn = false;
            if (PanelActive)
            {
                SelectServers(true, true);
            }
            else
            {
                MelonCoroutines.Start(SignInInPlace());
            }
        }

        bool required = NullRelay.Client.PlayerHandshake.AccountRequired;
        if (required && !_accountRequired && NullRelay.Client.PlayerHandshake.Guest && Active)
        {
            _waitingForAccount = true;
            AccountMenu.Open();
        }

        _accountRequired = required;
        if (!_waitingForAccount && !_signingIn)
        {
            return;
        }

        if (NullRelay.Client.PlayerHandshake.Verified || !Active)
        {
            _waitingForAccount = _signingIn = false;
            return;
        }

        if (_waitingForAccount && !AccountMenu.Visible)
        {
            _waitingForAccount = false;
            return;
        }

        if (_signingIn && !_switching && !NullRelay.Client.PlayerHandshake.SigningIn
            && NullRelay.Client.PlayerHandshake.Error.Length > 0
            && _session.Relay && _session.Relay.RelayState == RelayConnectionState.Disconnected)
        {
            _signingIn = false;
            _waitingForAccount = true;
            AccountMenu.Open();
        }
    }

    internal void AccountSubmitted()
    {
        _waitingForAccount = false;
        _pendingSignIn = Active;
    }

    private void SelectServers(bool useNullFrame, bool reconnect = false)
    {
        if (_session.IsSwitching || _switching)
        {
            return;
        }

        if (_session.Relay && _session.Relay.CurrentRoom != null)
        {
            _logger.Warning("Leave the current room before switching server groups.");
            return;
        }

        if (useNullFrame && ModUpdater.RequiredPending)
        {
            ModUpdater.Show();
            return;
        }

        if (useNullFrame && !NullRelay.Client.PlayerHandshake.HasAccount)
        {
            NullRelay.Client.PlayerHandshake.SubmitGuest(_nickname());
        }

        _signingIn = useNullFrame;
        if (useNullFrame)
        {
            NullRelay.Client.PlayerHandshake.DesiredNickname = _nickname();
        }

        MelonCoroutines.Start(SwitchServers(useNullFrame, reconnect));
    }

    private IEnumerator SignInInPlace()
    {
        _switching = true;
        _signingIn = true;
        NullRelay.Client.PlayerHandshake.DesiredNickname = _nickname();
        try
        {
            RelayTransport relay = _session.Relay;
            if (ServerMenu.NeedsDisconnect(relay))
            {
                ServerMenu.Disconnect(relay);
                float timeout = Time.realtimeSinceStartup + 10f;
                while (relay &&
                    (relay.RelayState != RelayConnectionState.Disconnected ||
                    relay.ClientTransport &&
                    relay.ClientTransport.GetConnectionState(false) != LocalConnectionState.Stopped))
                {
                    if (!Active || Time.realtimeSinceStartup >= timeout)
                    {
                        _signingIn = false;
                        yield break;
                    }

                    yield return null;
                }
            }

            if (!Active)
            {
                _signingIn = false;
                yield break;
            }

            if (!PrivateRelayMenu.Enabled)
            {
                _switchRoute(true);
            }

            if (_session.Relay)
            {
                _session.ApplyVersion(_session.Relay);
            }

            _session.IsSwitching = false;
            _menu.SelectedServer(1);
        }
        finally
        {
            _switching = false;
        }
    }

    private IEnumerator SwitchServers(bool useNullFrame, bool reconnect)
    {
        if (!reconnect && _session.SelectGroup(useNullFrame))
        {
            ClearLobbyRoomLists();
            _menu.SelectedServer(useNullFrame ? 1 : 0);
            _session.Relay.RequestRoomList();
            yield break;
        }

        _switching = true;
        _session.BeginSwitch(useNullFrame);
        _officialButton.interactable = _nullFrameButton.interactable = false;
        _menu.LobbyObject.SetActive(false);
        ClearLobbyRoomLists();

        try
        {
            if (ServerMenu.NeedsDisconnect(_session.Relay))
            {
                ServerMenu.Disconnect(_session.Relay);

                float timeout = Time.realtimeSinceStartup + 10f;

                while (_session.Relay &&
                    (_session.Relay.RelayState != RelayConnectionState.Disconnected ||
                    (_session.Relay.ClientTransport &&
                    _session.Relay.ClientTransport.GetConnectionState(false) != LocalConnectionState.Stopped)))
                {
                    if (!PanelActive)
                    {
                        yield break;
                    }

                    if (Time.realtimeSinceStartup >= timeout)
                    {
                        _logger.Warning("Timed out waiting for the previous relay connection to stop.");
                        yield break;
                    }

                    yield return null;
                }
            }

            if (!PanelActive)
            {
                yield break;
            }

            _switchRoute(useNullFrame);
            if (_session.Relay)
            {
                _session.ApplyVersion(_session.Relay);
            }

            _session.IsSwitching = false;
            _menu.SelectedServer(useNullFrame ? 1 : 0);
        }
        finally
        {
            _session.IsSwitching = false;
            _switching = false;

            if (_officialButton)
            {
                _officialButton.interactable = true;
            }

            if (_nullFrameButton)
            {
                _nullFrameButton.interactable = true;
            }
        }
    }

    private void ClearLobbyRoomLists()
    {
        if (!_menu || !_menu.LobbyObject)
        {
            return;
        }

        LobbyMenu lobby = _menu.LobbyObject.GetComponent<LobbyMenu>();
        if (lobby)
        {
            lobby.ClearRoomLists();
        }
    }

    internal bool Owns(MainMenu menu) => _menu == menu && !AddonMenu.MenuTemplate();
}
