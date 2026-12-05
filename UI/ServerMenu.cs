using System.Collections;
using Il2Cpp;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Relay;
using Il2CppInterop.Runtime;
using MelonLoader;
using NullServers.Network;
using NullServers.Players;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NullServers.UI;

internal sealed class ServerMenu
{
    private const int MaxAccountRetries = 3;
    private const float BrowseInterval = 10f;
    private const float OfficialRetryInterval = 15f;
    private const string SignInPrompt = "Sign in to your Nullframe account to continue.";
    private static ServerMenu _instance;
    private readonly RelaySession _session;
    private readonly MelonLogger.Instance _logger;
    private readonly CommunityMenu _community;
    private readonly UnifiedLobbyView _view;
    private readonly LegacyLobby _legacy;
    private readonly NullRelay.Client.LobbyBrowser _browser = new();
    private bool _admitting;
    private bool _background;
    private Action _afterSignIn;
    private bool _accountRequired;
    private string _handshakeError = "";
    private float _browseAt;
    private float _officialRetryAt;
    private float _officialWaitSince;
    private OfficialTransport _officialTransport;
    private bool _drawingBusyCreation;
    private MainMenu _menu;
    private LobbyMenu _lobby;
    private bool _open;
    private bool _operation;
    private bool _joining;
    private bool _hosting;
    private int _generation;
    private int _refreshResponse;
    private float _refreshAt;
    private float _refreshDeadline;
    private float _refreshFeedbackUntil;
    private float _joinDeadline;
    private string _codeJoin;
    private string _status;
    private string _removalNotice;
    private float _restoreLobbyUntil;
    private float _showRemovalUntil;
    private GUIStyle _hostChoice;
    private GUIStyle _hostSelected;
    private GUIStyle _hostStatus;

    internal static bool BrowserVisible => _instance?._view.Visible == true;
    internal static bool AccountScreen => BrowserVisible || LobbySettings.Legacy && _instance?._legacy.Active == true;
    internal static bool ControlsRelay => _instance?._open == true;

    internal ServerMenu(
        MelonLogger.Instance logger,
        RelaySession session,
        CommunityMenu community,
        PlayerProfiles profiles)
    {
        _instance = this;
        _session = session;
        _logger = logger;
        _community = community;
        _view = new UnifiedLobbyView(session, profiles, Join, Host, LookupCode, Refresh, Back);
        _legacy = new LegacyLobby(logger, session, SwitchRoute, () => profiles.Local.Nickname);
        session.RemovedFromRoom += OnRoomRemoved;
        NullRelay.Client.ModeratorPanel.RequestConnection = ConnectForModeration;
        NullRelay.Client.PlayerHandshake.Changed += () =>
        {
            string error = NullRelay.Client.PlayerHandshake.Error;
            if (error.Length > 0 && error != _handshakeError)
            {
                _logger.Warning("Nullframe relay: " + error);
            }

            _handshakeError = error;
        };
    }

    private void Open(MainMenu menu)
    {
        _menu = menu;
        _open = true;
        _operation = _joining = _hosting = false;
        _generation++;
        _session.Directory.Clear();
        _refreshDeadline = _refreshFeedbackUntil = 0f;
        _view.RefreshCaption = "Refresh";
        _view.ClearMessage();
        _status = null;
        _afterSignIn = null;
        _browseAt = _officialRetryAt = 0f;
        _officialWaitSince = Time.unscaledTime;
        NullRelay.Client.PlayerHandshake.DesiredNickname = _view.InitialNickname;

        if (menu.ServerPanel)
        {
            menu.ServerPanel.SetActive(false);
        }

        if (menu.LobbyObject)
        {
            _lobby = menu.LobbyObject.GetComponent<LobbyMenu>();

            if (_lobby)
            {
                _lobby.IsHosting = false;
                if (_session.ConnectionReady)
                {
                    _lobby.gameObject.SetActive(true);
                }
            }
        }
    }

    private void OnRoomRemoved(RelayRoomLeaveReason reason)
    {
        if (LobbySettings.Legacy)
        {
            return;
        }

        _removalNotice = reason == RelayRoomLeaveReason.KickedByModerator
            ? "A moderator removed you from the game."
            : "You were kicked from the game.";
        _restoreLobbyUntil = Time.unscaledTime + 20f;
        _showRemovalUntil = 0f;
        _generation++;
        _operation = _joining = _hosting = false;
    }

    private void RestoreLobbyAfterRemoval()
    {
        if (_restoreLobbyUntil == 0f)
        {
            return;
        }

        if (LobbySettings.Legacy || Time.unscaledTime >= _restoreLobbyUntil)
        {
            _restoreLobbyUntil = 0f;
            return;
        }

        if (_session.ReturningToMenu || _session.IsSwitching ||
            _session.Relay && _session.Relay.CurrentRoom != null)
        {
            return;
        }

        MainMenu menu = _menu ? _menu : UnityEngine.Object.FindObjectOfType<MainMenu>();
        if (!menu || !menu.LobbyObject || (!_open && !menu.LobbyObject.activeInHierarchy))
        {
            return;
        }

        LobbyMenu lobby = menu.LobbyObject.GetComponent<LobbyMenu>();
        if (!lobby)
        {
            return;
        }

        _restoreLobbyUntil = 0f;
        _showRemovalUntil = Time.unscaledTime + 10f;
        if (!_open || menu != _menu)
        {
            Open(menu);
        }

        _lobby = lobby;
        _lobby.IsHosting = false;
        _refreshAt = Time.unscaledTime;
        _refreshDeadline = _refreshFeedbackUntil = 0f;
        _view.RefreshCaption = "Refresh";
        _status = null;
        _view.ClearMessage();
    }

    internal void Update()
    {
        _legacy.Update();
        RestoreLobbyAfterRemoval();
        if (!_open || !_menu || !_lobby)
        {
            _view.Hide();
            return;
        }

        if (!_session.LookingUpRoom && _session.Relay && _session.Relay.CurrentRoom != null)
        {
            _view.Hide();
            _open = false;
            return;
        }

        UpdateNullframeList();
        UpdateOfficialHome();
        RunAfterSignIn();

        if (_joining && (_session.LobbyError != null || Time.unscaledTime > _joinDeadline))
        {
            _joining = false;
            string code = _codeJoin;
            _codeJoin = null;
            if (code != null && _session.JoinFailure == RelayRoomResult.RoomNotFound)
            {
                _session.ClearLobbyError();
                _status = null;
                LookupCode(code, true);
            }
            else
            {
                _status = _session.LobbyError ?? "The room did not answer. Refresh the list and try again.";
            }
        }

        UpdateRefreshFeedback();
        if (!_operation
            && !_joining
            && _refreshDeadline == 0f
            && _session.ConnectionReady
            && Time.unscaledTime >= _refreshAt)
        {
            _session.ClearLobbyError();
            RequestRoomList(false);
        }

        if (_hosting)
        {
            if (_operation)
            {
                _lobby.IsHosting = true;
            }
            else if (!_lobby.IsHosting)
            {
                _hosting = false;
            }
        }

        bool visible = !_community.Visible && _session.AddonNotice == null && !_hosting;
        if (visible)
        {
            bool busy = _operation && !_background || _joining;
            string status = !busy && Time.unscaledTime < _showRemovalUntil
                ? _removalNotice
                : _status ?? (_session.Directory.Ready ? "Choose a room to join." : "Loading rooms...");
            _view.Show(status, busy);
        }
        else
        {
            _view.Hide();
        }
    }

    internal static void AccountSubmitted()
    {
        ServerMenu self = _instance;
        if (self == null)
        {
            return;
        }

        if (!self._open)
        {
            self._legacy.AccountSubmitted();
            return;
        }

        self._generation++;
        self._operation = self._joining = self._background = false;
        self._session.IsSwitching = false;
        self._status = "Signing in to Nullframe...";
        MelonCoroutines.Start(self.Connect(true, () => self._status = null, ++self._generation, reconnect: true));
    }

    internal static void AccountSignedOut()
    {
        ServerMenu self = _instance;
        if (self == null)
        {
            return;
        }

        self._generation++;
        self._operation = self._joining = self._background = false;
        self._afterSignIn = null;
        self._officialRetryAt = 0f;
        self._status = null;
    }

    internal static void CancelAccount()
    {
        ServerMenu self = _instance;
        if (self == null)
        {
            return;
        }

        self._afterSignIn = null;
        if (self._status == "Signing in to Nullframe..." || self._status == SignInPrompt)
        {
            self._status = null;
        }
    }

    private bool RequireAccount(Action retry)
    {
        if (NullRelay.Client.PlayerHandshake.HasAccount)
        {
            return false;
        }

        if (_hosting)
        {
            LeaveCreation();
        }

        _afterSignIn = retry;
        _status = SignInPrompt;
        AccountMenu.Open();
        return true;
    }

    private void RunAfterSignIn()
    {
        bool required = NullRelay.Client.PlayerHandshake.AccountRequired;
        if (required && !_accountRequired && !NullRelay.Client.PlayerHandshake.HasAccount)
        {
            _joining = false;
            _status = NullRelay.Client.PlayerHandshake.Error;
            AccountMenu.Open();
        }

        _accountRequired = required;
        if (_afterSignIn == null || _operation || _joining || AccountMenu.Visible ||
            !NullRelay.Client.PlayerHandshake.Verified || NullRelay.Client.PlayerHandshake.Guest ||
            NullRelay.Client.PlayerHandshake.RecoveryCode.Length > 0)
        {
            return;
        }

        Action next = _afterSignIn;
        _afterSignIn = null;
        next();
    }

    private void UpdateNullframeList()
    {
        if (_browser.TryTake(out NullRelay.Client.LobbySnapshot snapshot) &&
            (!_session.IsNullFrame || !_session.ConnectionReady))
        {
            if (snapshot.Succeeded)
            {
                _session.Directory.Replace(
                    LobbyGroup.Nullframe,
                    snapshot.Rooms.Select(room => new LobbyRoom(
                        room.Id,
                        room.Name,
                        room.RoomData,
                        room.PlayerCount,
                        room.MaxPlayers,
                        room.IsVisible)),
                    _session.OfficialVersion,
                    snapshot.TotalPlayers);
            }
            else
            {
                _session.Directory.Fail(LobbyGroup.Nullframe, "The Nullframe relay is not answering. Retrying...");
                _logger.Debug("Nullframe room list: " + snapshot.Error);
            }
        }

        if (_session.IsNullFrame && _session.ConnectionReady || _browser.Busy || Time.unscaledTime < _browseAt)
        {
            return;
        }

        _browseAt = Time.unscaledTime + BrowseInterval;
        NullRelay.Client.ClientSettings settings = NullRelay.Client.Core.Settings;
        _browser.Start(settings.Address, settings.Port, NullRelay.Protocol.PlayerAuthentication.Version);
    }

    private bool ConnectForModeration()
    {
        if (!_open || !_menu || !NullRelay.Client.PlayerHandshake.HasAccount || _joining || _hosting ||
            _operation && !_background)
        {
            return false;
        }

        if (!_session.IsNullFrame || !_session.ConnectionReady)
        {
            MelonCoroutines.Start(Connect(true, null, ++_generation));
        }

        return true;
    }

    private void UpdateOfficialHome()
    {
        if (_operation || _joining || _hosting || _afterSignIn != null || AccountMenu.Visible ||
            NullRelay.Client.ModeratorPanel.IsOpen || NullRelay.Client.ModeratorPanel.Waiting ||
            _session.AddonNotice != null || _session.Downloads?.Busy == true ||
            _session.Downloads?.Connecting == true || Time.unscaledTime < _officialRetryAt)
        {
            return;
        }

        if (!_session.IsNullFrame && _session.ConnectionReady)
        {
            _officialWaitSince = Time.unscaledTime;
            return;
        }

        if (!_menu.Updater || _menu.Updater.Servers?.Count is not > 0)
        {
            if (Time.unscaledTime - _officialWaitSince >= 10f)
            {
                OfficialUnavailable("The ZeoWorks server list is not available.");
            }

            return;
        }

        _background = true;
        MelonCoroutines.Start(Connect(false, null, ++_generation, background: true));
    }

    private void OfficialUnavailable(string reason)
    {
        _officialRetryAt = Time.unscaledTime + OfficialRetryInterval;
        _officialWaitSince = _officialRetryAt;
        _session.Directory.Fail(LobbyGroup.ZeoWorks, reason + " Retrying in " + (int)OfficialRetryInterval + " s.");
    }

    private void Refresh()
    {
        if (_operation && !_background || _joining || _refreshDeadline > 0f)
        {
            return;
        }

        _browseAt = 0f;
        if (!_session.ConnectionReady)
        {
            _officialRetryAt = 0f;
            _officialWaitSince = Time.unscaledTime;
            _refreshFeedbackUntil = Time.unscaledTime + 3f;
            _view.RefreshCaption = "Retrying...";
            return;
        }

        _session.ClearLobbyError();
        RequestRoomList(true);
    }

    private void RequestRoomList(bool refresh)
    {
        float now = Time.unscaledTime;
        _refreshAt = now + 10f;
        if (refresh)
        {
            _refreshResponse = _session.Directory.Responses;
            _refreshDeadline = now + 8f;
            _refreshFeedbackUntil = 0f;
            _view.RefreshCaption = "Refreshing...";
        }

        if (!_session.Relay.RequestRoomList() && refresh)
        {
            FinishRefresh("Refresh failed");
        }
    }

    private void UpdateRefreshFeedback()
    {
        if (_refreshDeadline > 0f)
        {
            if (_session.Directory.Responses != _refreshResponse)
            {
                FinishRefresh("Updated");
            }
            else if (Time.unscaledTime >= _refreshDeadline)
            {
                FinishRefresh("Refresh timed out");
            }
        }
        else if (_refreshFeedbackUntil > 0f && Time.unscaledTime >= _refreshFeedbackUntil)
        {
            _refreshFeedbackUntil = 0f;
            _view.RefreshCaption = "Refresh";
        }
    }

    private void FinishRefresh(string caption)
    {
        _refreshDeadline = 0f;
        _refreshFeedbackUntil = Time.unscaledTime + 3f;
        _view.RefreshCaption = caption;
    }

    private void Access(bool nullframe, Action allowed)
    {
        if (_operation && !_background || _joining)
        {
            return;
        }

        if (nullframe && ModUpdater.RequiredPending)
        {
            _status = "Update NullServers to play on Nullframe servers.";
            ModUpdater.Show();
            return;
        }

        _showRemovalUntil = 0f;
        if (nullframe && !_session.CommunityAccepted)
        {
            _view.Hide();
            _community.Enter(allowed);
        }
        else
        {
            allowed();
        }
    }

    private IEnumerator Connect(
        bool nullframe,
        Action ready,
        int generation,
        bool refresh = false,
        bool background = false,
        bool reconnect = false)
    {
        _background = background;
        IEnumerator operation = ConnectCore(nullframe, ready, generation, refresh, background, reconnect);
        try
        {
            while (true)
            {
                bool running;
                try
                {
                    running = operation.MoveNext();
                }
                catch (Exception exception)
                {
                    Report("Cannot connect to the lobby. Press Refresh to retry.", background);
                    _logger.Warning("Lobby connection failed: " + exception.Message);
                    running = false;
                }

                if (!running)
                {
                    yield break;
                }

                yield return operation.Current;
            }
        }
        finally
        {
            (operation as IDisposable)?.Dispose();
            if (generation == _generation)
            {
                _session.IsSwitching = false;
                _operation = _background = false;
            }
        }
    }

    private void Report(string message, bool background)
    {
        if (background)
        {
            OfficialUnavailable(message);
        }
        else
        {
            _status = message;
        }
    }

    private void SwitchRoute(bool nullframe)
    {
        if (PrivateRelayMenu.Enabled == nullframe)
        {
            return;
        }

        RelayTransport relay = _session.Relay;
        if (nullframe)
        {
            _officialTransport = OfficialTransport.Capture(relay);
        }
        else
        {
            NullRelay.Client.PlayerHandshake.Disconnected();
        }

        NullRelay.Client.Core.Enabled = nullframe;
        if (!nullframe)
        {
            _officialTransport?.Restore(relay);
        }

        _logger.Msg(nullframe ? "Lobby route: Nullframe relay." : "Lobby route: ZeoWorks relay.");
    }

    private IEnumerator ConnectCore(
        bool nullframe,
        Action ready,
        int generation,
        bool refresh,
        bool background,
        bool reconnect)
    {
        _operation = true;
        string connectingStatus = nullframe ? "Connecting to Nullframe..." : "Connecting to ZeoWorks...";
        if (!background)
        {
            _status = connectingStatus;
        }

        try
        {
            if (nullframe && !NullRelay.Client.PlayerHandshake.CanSignIn)
            {
                _status = SignInPrompt;
                yield break;
            }

            RelayTransport relay = _session.Relay;
            bool switching = reconnect || _session.IsNullFrame != nullframe || PrivateRelayMenu.Enabled != nullframe ||
                relay && relay.IsConnectedToRelay && !_session.AuthenticatedFor(nullframe);
            bool connecting = !switching
                && relay
                && relay.RelayState != RelayConnectionState.Disconnected
                && !relay.IsConnectedToRelay;

            if (switching || !_session.ConnectionReady && !connecting)
            {
                _session.BeginSwitch(nullframe);

                if (NeedsDisconnect(relay))
                {
                    float reconnectAt = Time.realtimeSinceStartup + 0.4f;
                    Disconnect(relay);
                    float deadline = Time.realtimeSinceStartup + 10f;
                    while (NeedsDisconnect(relay) || Time.realtimeSinceStartup < reconnectAt)
                    {
                        if (!_open || generation != _generation)
                        {
                            yield break;
                        }

                        if (Time.realtimeSinceStartup >= deadline)
                        {
                            Report("The previous connection did not close. Try again.", background);
                            yield break;
                        }

                        yield return null;
                    }
                }

                if (!_open || generation != _generation)
                {
                    yield break;
                }

                SwitchRoute(nullframe);
                _session.IsSwitching = false;
                if (!SelectServer(background))
                {
                    yield break;
                }

                if (_menu.ServerPanel)
                {
                    _menu.ServerPanel.SetActive(false);
                }

                if (_session.Relay && _session.Relay.RelayState == RelayConnectionState.Disconnected)
                {
                    _session.ApplyVersion(_session.Relay);
                    _session.Relay.ConnectToRelay();
                }
            }

            float connectDeadline = Time.realtimeSinceStartup + 20f;
            float retryAt = 0f;
            int retries = 0;
            while (!_session.ConnectionReady)
            {
                if (!_open || generation != _generation)
                {
                    yield break;
                }

                float now = Time.realtimeSinceStartup;
                if (_session.AuthenticationFailure is { } failure)
                {
                    if (failure != RelayAuthResult.AccountAlreadyConnected
                        || retries >= MaxAccountRetries
                        || now >= connectDeadline)
                    {
                        Report(nullframe && NullRelay.Client.PlayerHandshake.Error.Length > 0
                            ? NullRelay.Client.PlayerHandshake.Error
                            : AuthenticationError(failure), background);
                        yield break;
                    }

                    if (retryAt == 0f)
                    {
                        retryAt = now + 0.75f * (1 << retries);
                        if (!background)
                        {
                            _status = "Waiting for the relay to release your previous session...";
                        }
                    }

                    RelayTransport current = _session.Relay;
                    if (now >= retryAt && current && !NeedsDisconnect(current))
                    {
                        retries++;
                        retryAt = 0f;
                        if (!background)
                        {
                            _status = connectingStatus;
                        }

                        if (!_session.RetryAuthentication())
                        {
                            Report("Could not restart the lobby connection. Try again.", background);
                            yield break;
                        }
                    }
                }
                else if (now >= connectDeadline)
                {
                    RelayTransport stalled = _session.Relay;
                    _logger.Warning("Relay connection not ready after 20 s: route "
                        + (PrivateRelayMenu.Enabled ? "Nullframe" : "ZeoWorks")
                        + "; group " + (_session.IsNullFrame ? "Nullframe" : "ZeoWorks")
                        + "; state " + (stalled ? stalled.RelayState + ", connected " + stalled.IsConnectedToRelay : "none")
                        + "; signed in " + NullRelay.Client.PlayerHandshake.Verified
                        + ", signing in " + NullRelay.Client.PlayerHandshake.SigningIn
                        + "; version " + _session.ConnectionVersion + "/" + _session.SelectedVersion
                        + "; switching " + _session.IsSwitching
                        + "; relay message: " + (NullRelay.Client.PlayerHandshake.Error.Length > 0
                            ? NullRelay.Client.PlayerHandshake.Error
                            : "none") + ".");
                    Report(nullframe
                        ? "Cannot connect to the Nullframe relay. Check your connection and retry."
                        : "Cannot reach the ZeoWorks servers.", background);
                    yield break;
                }

                yield return null;
            }

            if (!_session.SelectGroup(nullframe))
            {
                Report("Leave the current room before choosing a server group.", background);
                yield break;
            }

            RequestRoomList(refresh);
            if (!background)
            {
                _status = null;
            }

            _officialWaitSince = Time.unscaledTime;
            ready?.Invoke();
        }
        finally
        {
            if (generation == _generation)
            {
                _session.IsSwitching = false;
                _operation = _background = false;
            }
        }
    }

    private static string AuthenticationError(RelayAuthResult result) => result switch
    {
        RelayAuthResult.AccountAlreadyConnected => "This account is still connected to the relay. Close any other game instance and retry.",
        RelayAuthResult.InvalidCredentials => "The relay rejected your login. Sign in again and retry.",
        _ => $"Relay authentication failed ({result}). Try again."
    };

    private bool SelectServer(bool background)
    {
        try
        {
            if (!PrivateRelayMenu.Enabled)
            {
                if (!_menu.Updater || _menu.Updater.Servers?.Count is not > 0)
                {
                    Report("The ZeoWorks server list is not available.", background);
                    return false;
                }

                _menu.SelectedServer(0);
                return true;
            }

            if (!_menu.LobbyObject)
            {
                Report("The game lobby is not available yet. Press Refresh to retry.", background);
                return false;
            }

            _menu.PreparePrivateLobby();
            _lobby = _menu.LobbyObject.GetComponent<LobbyMenu>();
            _lobby.IsHosting = _hosting;
            return true;
        }
        catch (Exception exception)
        {
            Report("Cannot connect to the lobby. Press Refresh to retry.", background);
            _logger.Warning("Lobby connection failed: " + exception.Message);
            return false;
        }
    }

    private void Join(LobbyRoom room)
    {
        if (room == null || !room.Joinable)
        {
            return;
        }

        if (room.Group == LobbyGroup.Nullframe && !NullRelay.Client.PlayerHandshake.HasAccount)
        {
            if (!room.Guests)
            {
                RequireAccount(() => Join(room));
                return;
            }

            NullRelay.Client.PlayerHandshake.SubmitGuest(_view.InitialNickname);
        }

        Access(room.Group == LobbyGroup.Nullframe, () => MelonCoroutines.Start(Connect(room.Group == LobbyGroup.Nullframe, () =>
        {
            _codeJoin = null;
            _session.RememberRoom(room);
            _session.ClearLobbyError();
            _lobby.JoinRoom(room.Id);
            _joining = _session.AddonNotice == null;
            _joinDeadline = Time.unscaledTime + 20f;
            _status = _joining ? "Joining " + room.Name + "..." : null;
        }, ++_generation)));
    }

    private void LookupCode(string code) => LookupCode(
        code,
        _session.Directory.Error(LobbyGroup.ZeoWorks) != null && !_session.Directory.IsReady(LobbyGroup.ZeoWorks));

    private void LookupCode(string code, bool nullframe)
    {
        if (nullframe && RequireAccount(() => LookupCode(code, true)))
        {
            return;
        }

        if (!nullframe)
        {
            Access(false, () => MelonCoroutines.Start(Connect(false, () => JoinCode(code), ++_generation)));
            return;
        }

        Access(true, () => MelonCoroutines.Start(ResolveCode(code, ++_generation)));
    }

    private void JoinCode(string code)
    {
        _view.ProfileGroup = LobbyGroup.ZeoWorks;
        _session.ClearLobbyError();
        _codeJoin = code;
        _lobby.JoinRoom(code);
        _joining = _session.AddonNotice == null;
        _joinDeadline = Time.unscaledTime + 20f;
        _status = _joining ? "Joining room " + code + "..." : null;
    }

    private IEnumerator ResolveCode(string code, int generation)
    {
        yield return Connect(true, null, generation);
        if (!_open || generation != _generation || !_session.ConnectionReady)
        {
            yield break;
        }

        _operation = true;
        _session.LookingUpRoom = true;
        _session.LookupResult = null;
        _session.ClearLobbyError();
        _status = "Looking up room " + code + "...";
        LobbyRoom room = null;

        try
        {
            _session.Relay._relay.SendJoinRoom(code);
            float deadline = Time.realtimeSinceStartup + 12f;

            while (_session.LookupResult == null && _session.LobbyError == null && Time.realtimeSinceStartup < deadline)
            {
                if (!_open || generation != _generation)
                {
                    yield break;
                }

                yield return null;
            }

            if (!_open || generation != _generation)
            {
                yield break;
            }

            room = _session.LookupResult;
            while (_session.Relay && _session.Relay.CurrentRoom != null && Time.realtimeSinceStartup < deadline)
            {
                if (!_open || generation != _generation)
                {
                    yield break;
                }

                yield return null;
            }

            if (!_open || generation != _generation)
            {
                yield break;
            }

            if (_session.Relay && _session.Relay.CurrentRoom != null)
            {
                _session.Relay.DisconnectFromRelay();
                room = null;
            }

            if (room == null && _session.LobbyError == null && _session.Relay)
            {
                _session.Relay.DisconnectFromRelay();
            }

            _status = _session.LobbyError ?? "Room not found. Check the code and try again.";
        }
        finally
        {
            _session.LookingUpRoom = false;
            _session.LookupResult = null;
            _operation = false;
        }

        if (!_open || generation != _generation)
        {
            yield break;
        }

        if (room != null)
        {
            _view.ProfileGroup = room.Group;
            if (room.Joinable)
            {
                Join(room);
            }
            else
            {
                _status = room.Open ? "This room is full." : "This room is closed to new players.";
            }
        }
    }

    private void Host(LobbyGroup group)
    {
        if (group == LobbyGroup.Nullframe && RequireAccount(() => Host(LobbyGroup.Nullframe)))
        {
            return;
        }

        Access(group == LobbyGroup.Nullframe, () =>
        {
            if (!_lobby)
            {
                return;
            }

            _hosting = true;
            _lobby.IsHosting = true;
            _view.Hide();
            MelonCoroutines.Start(Connect(group == LobbyGroup.Nullframe, () =>
            {
                _view.ProfileGroup = group;
                _lobby.IsHosting = true;
            }, ++_generation));
        });
    }

    private void LeaveCreation()
    {
        _generation++;
        _hosting = _operation = false;
        _status = null;
        _session.IsSwitching = false;
        _lobby.IsHosting = false;
    }

    internal static bool NeedsDisconnect(RelayTransport relay) => relay && !relay.OfflineMode &&
        (relay.RelayState != RelayConnectionState.Disconnected ||
        relay.ClientTransport && relay.ClientTransport.GetConnectionState(false) != LocalConnectionState.Stopped);

    internal static void Disconnect(RelayTransport relay)
    {
        if (!NeedsDisconnect(relay))
        {
            return;
        }

        if (!relay.ClientTransport || relay.ClientTransport.GetConnectionState(false) == LocalConnectionState.Stopped)
        {
            relay.HandleRelayDisconnected(RelayRoomLeaveReason.Requested);
        }
        else
        {
            relay.DisconnectFromRelay();
        }
    }

    internal static void DisconnectForLogout()
    {
        ServerMenu self = _instance;
        if (self == null)
        {
            return;
        }

        if (self._open && self._menu)
        {
            self.Back();
        }

        Disconnect(self._session.Relay);
    }

    internal void ReturnToMainMenu()
    {
        string scene = SceneManager.GetActiveScene().name;
        if (scene == "Updater")
        {
            return;
        }

        if (scene == "MainMenu")
        {
            if (!_menu)
            {
                _menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
            }

            if (_menu)
            {
                Back();
            }

            return;
        }

        NetBootstrap bootstrap = NetBootstrap.Current;
        if (bootstrap)
        {
            string menuScene = bootstrap._menuScene;
            bootstrap.LeaveToScene(string.IsNullOrEmpty(menuScene) ? "MainMenu" : menuScene);
        }
        else
        {
            SceneManager.LoadScene("MainMenu");
        }
    }

    private void Back()
    {
        bool keepConnection = _session.ConnectionReady && _session.Relay.CurrentRoom == null;
        _open = false;
        _restoreLobbyUntil = _showRemovalUntil = 0f;
        _generation++;
        _operation = _joining = _hosting = false;
        _session.LookingUpRoom = false;
        _session.LookupResult = null;
        _session.IsSwitching = false;
        _view.Hide();
        _menu.ReturnToMenu();

        if (!keepConnection && NeedsDisconnect(_session.Relay))
        {
            try
            {
                Disconnect(_session.Relay);
            }
            catch (Exception exception)
            {
                _logger.Warning("Lobby disconnect failed: " + exception.Message);
            }
        }
    }

    internal static bool BeforeShowLobby(MainMenu menu)
    {
        ServerMenu self = _instance;
        if (self._open && self._menu == menu)
        {
            return false;
        }

        if (!self._admitting)
        {
            if (LobbySettings.Legacy && self._legacy.Owns(menu))
            {
                return true;
            }

            self._community.Enter(() =>
            {
                if (!menu)
                {
                    return;
                }

                self._admitting = true;

                try
                {
                    menu.ShowLobby();
                }
                finally
                {
                    self._admitting = false;
                }
            });
            return false;
        }

        if (LobbySettings.Legacy)
        {
            return true;
        }

        if (!PrivateRelayMenu.Enabled)
        {
            self._session.PrepareOfficialLobby();
            return true;
        }

        menu.PreparePrivateLobby();
        self.Open(menu);
        return false;
    }

    internal static void AfterShowLobby(MainMenu menu)
    {
        if (LobbySettings.Legacy)
        {
            _instance._legacy.ConfigureServerButtons(menu);
        }
        else
        {
            _instance.Open(menu);
        }
    }

    internal static void AfterLobbyMessage(LobbyMenu menu, string message)
    {
        ServerMenu self = _instance;
        if (self is { _open: true, _joining: true } && menu == self._lobby)
        {
            self._session.ReportLobbyError(message);
        }
    }

    internal static bool BeforeLobby(LobbyMenu menu)
    {
        ServerMenu self = _instance;
        if (AccountMenu.CoversGameMenu)
        {
            return false;
        }

        if (!LobbySettings.Legacy && self._restoreLobbyUntil > Time.unscaledTime && !menu.IsHosting)
        {
            return false;
        }

        if (!self._open || menu != self._lobby)
        {
            return true;
        }

        return menu.IsHosting
            && !self._operation
            && self._session.ConnectionReady
            && !self._community.Visible
            && !AccountMenu.CoversGameMenu
            && self._session.AddonNotice == null;
    }

    private void PrepareHostStyles(LobbyMenu menu)
    {
        if (_hostChoice != null)
        {
            return;
        }

        GUIStyle source = menu.Skin.customStyles.Length > 0 ? menu.Skin.customStyles[0] : menu.Skin.button;
        _hostChoice = MenuUi.TextStyle(source, alignment: TextAnchor.MiddleCenter);
        var template = AddonMenu.MenuTemplate(true);
        Font font = template
            ? template.GetComponentInChildren(
                Il2CppType.Of<UnityEngine.UI.Text>(),
                true).Cast<UnityEngine.UI.Text>().font
            : source.font;
        _hostChoice.font = font;
        _hostChoice.normal.textColor = Color.white;
        _hostSelected = new GUIStyle(_hostChoice);
        _hostSelected.normal.textColor = Color.red;
        _hostStatus = MenuUi.TextStyle(menu.Skin.label, alignment: TextAnchor.MiddleCenter, wordWrap: true);
        _hostStatus.font = font;
        _hostStatus.normal.textColor = Color.white;
    }

    internal static bool EnableCreationBack(Rect rect, string caption)
    {
        ServerMenu self = _instance;
        if (self?._drawingBusyCreation != true || GUI.enabled || rect.x > Screen.width * 0.15f || rect.y < Screen.height * 0.85f ||
            caption?.EndsWith($">{self._lobby.BackCaption}</size>", StringComparison.Ordinal) != true)
        {
            return false;
        }

        GUI.enabled = true;
        return true;
    }

    internal static void AfterLobby(LobbyMenu menu)
    {
        ServerMenu self = _instance;
        if (!self._open
            || menu != self._lobby
            || !self._hosting
            || AccountMenu.CoversGameMenu
            || self._community.Visible
            || self._session.AddonNotice != null)
        {
            return;
        }

        self.PrepareHostStyles(menu);
        using MenuUi.State state = new(menu.Skin);
        bool busy = self._operation || !self._session.ConnectionReady;

        if (busy)
        {
            GUI.enabled = false;
            self._drawingBusyCreation = true;
            try
            {
                menu.DrawCreationMenu();
            }
            finally
            {
                self._drawingBusyCreation = false;
            }

            if (!menu.IsHosting)
            {
                self.LeaveCreation();
                return;
            }

            GUI.color = GUI.contentColor = GUI.backgroundColor = Color.white;
        }

        float y = Screen.height * 0.915f;
        float height = Screen.height * 0.055f;
        self._hostStatus.fontSize = Mathf.Max(16, Screen.height / 42);
        float width = Screen.width * 0.14f;
        float gap = Screen.width * 0.012f;
        float x = (Screen.width - 2f * width - gap) * 0.5f;
        self._hostChoice.fontSize = self._hostSelected.fontSize = Mathf.Max(18, Screen.height / 32);
        GUI.enabled = !self._operation && !menu.IsCreatingRoom;
        bool nf = self._session.IsNullFrame;
        if (GUI.Button(new Rect(x, y, width, height), "Nullframe", nf ? self._hostSelected : self._hostChoice)
            && (!nf || busy))
        {
            self.Host(LobbyGroup.Nullframe);
        }

        if (GUI.Button(new Rect(x + width + gap, y, width, height), "ZeoWorks", nf
            ? self._hostChoice
            : self._hostSelected)
            && (nf || busy))
        {
            self.Host(LobbyGroup.ZeoWorks);
        }

        if (busy)
        {
            float statusWidth = Screen.width * 0.64f;
            GUI.Label(new Rect((Screen.width - statusWidth) * 0.5f, y - height, statusWidth, height),
                self._status ?? "Connection failed. Select a server to retry.", self._hostStatus);
        }
    }
}
