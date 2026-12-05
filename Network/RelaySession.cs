using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Il2Cpp;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Relay;
using MelonLoader;
using NullServers.Additional;
using NullServers.Content;
using NullServers.Room;
using NullServers.Sandbox;
using NullServers.Server;
using NullServers.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NullServers.Network;

internal sealed class RelaySession
{
    internal const string NullFrameGameVersion = "S3-NC";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static RelaySession _instance;
    private readonly MelonLogger.Instance _logger;
    private readonly Dictionary<string, string> _roomVersions = new();
    private readonly Dictionary<string, string> _roomNameColors = new();
    private readonly RoomOptions _options;
    private readonly Dictionary<string, RoomRequirements> _roomContent = new();
    private AddonRequirement[] _activeAddons = Array.Empty<AddonRequirement>();
    private string _activeContent;
    private FrameworkManifest _content;
    private FrameworkManifest _contentSource;
    private AddonRequirement[] _contentAddons;
    private FrameworkManifest _contentView;

    internal FrameworkManifest Content
    {
        get
        {
            AddonRequirement[] addons = Addons;
            if (!ReferenceEquals(_contentSource, _content) || !ReferenceEquals(_contentAddons, addons))
            {
                _contentSource = _content;
                _contentAddons = addons;
                _contentView = _content.For(Uses(addons, Dependencies.Weapons), Uses(
                    addons,
                    Dependencies.Customization),
                    Uses(addons, Dependencies.NPCs), Uses(addons, Dependencies.Maps));
            }

            return _contentView;
        }
        set => _content = value;
    }

    private static bool Uses(AddonRequirement[] addons, string id) => addons.Any(addon => addon.Id == id);

    internal string ContentHash => Content.Fingerprint;
    internal AddonRequirement[] Addons => Frameworks.Selected;
    internal AddonNotice AddonNotice { get; set; }
    internal string LastRoomId { get; private set; }
    internal ContentDownloads Downloads { get; set; }
    internal SandboxAssets Props { get; set; }

    internal bool UsesWeapons => Uses(_activeAddons, Dependencies.Weapons);

    private string _officialVersion;
    private string _connectionVersion;
    private int _listedRooms = -1;
    private int _visibleRooms = -1;
    private bool _editingRoom;
    private bool _returningToMenu;
    private string _communityDenial;

    internal GlobalBlacklist Blacklist { get; } = new();
    internal bool CommunityAccepted { get; set; }

    internal event Action<string> AccessDenied;
    internal event Action<RelayRoomLeaveReason> RemovedFromRoom;

    internal RelayTransport Relay { get; private set; }
    internal bool IsNullFrame { get; private set; } = true;
    internal bool IsSwitching { get; set; }
    internal bool ReturningToMenu => _returningToMenu;
    internal bool HoldRoomClosed { get; set; }

    internal LobbyDirectory Directory { get; } = new();
    internal string OfficialVersion => _officialVersion ?? Application.version;
    internal bool ConnectionReady => Relay && IsReady(Relay);
    internal string LobbyError { get; private set; }
    internal RelayRoomResult? JoinFailure { get; private set; }
    internal RelayAuthResult? AuthenticationFailure { get; private set; }
    internal bool LookingUpRoom { get; set; }
    internal LobbyRoom LookupResult { get; set; }

    internal void ClearLobbyError()
    {
        LobbyError = null;
        JoinFailure = null;
    }

    internal void ReportLobbyError(string message)
    {
        if (LobbyError == null && !string.IsNullOrWhiteSpace(message))
        {
            LobbyError = message.Trim();
        }
    }

    internal void RememberRoom(LobbyRoom room)
    {
        _roomVersions[room.Id] = room.Group == LobbyGroup.Nullframe ? NullFrameGameVersion : OfficialVersion;
        RoomRequirements.TryRead(room.Data, out var requirements);
        _roomContent[room.Id] = requirements;
        _roomNameColors[room.Id] = RoomOptions.ReadNameColor(room.Data);
    }

    internal string SelectedVersion => VersionFor(IsNullFrame);

    internal string ConnectionVersion => _connectionVersion ?? "none";

    private string VersionFor(bool nullframe) => nullframe ? NullFrameGameVersion : OfficialVersion;

    internal bool AuthenticatedFor(bool nullframe) => Relay && Relay.IsConnectedToRelay &&
        PrivateRelayMenu.Enabled == nullframe && _connectionVersion == VersionFor(nullframe);

    internal void RefreshAddons() => _content = FrameworkContent.Create(Props);

    private bool CheckCommunity(RelayTransport relay) => !IsNullFrame ||
        PrivateRelayMenu.Enabled && CommunityAccepted && NullRelay.Client.PlayerHandshake.Verified;

    internal void RejectCommunity(string reason)
    {
        CommunityAccepted = false;
        if (_communityDenial != reason)
        {
            _communityDenial = reason;
            AccessDenied?.Invoke(reason);
        }

        if (Relay && Relay.CurrentRoom != null)
        {
            if (!_returningToMenu)
            {
                _returningToMenu = true;
                MelonCoroutines.Start(ReturnToMenu(Relay, Relay.CurrentRoom.Id));
            }
        }
        else if (Relay)
        {
            Relay.DisconnectFromRelay();
        }
    }

    internal RelaySession(RoomOptions options, MelonLogger.Instance logger)
    {
        _instance = this;
        _options = options;
        _logger = logger;
    }

    internal bool SelectGroup(bool useNullFrame)
    {
        if (!ConnectionReady || Relay.CurrentRoom != null || !AuthenticatedFor(useNullFrame))
        {
            return false;
        }

        if (IsNullFrame == useNullFrame)
        {
            return true;
        }

        SetGroup(useNullFrame);
        ApplyVersion(Relay);
        return true;
    }

    internal void BeginSwitch(bool useNullFrame)
    {
        AuthenticationFailure = null;
        IsSwitching = true;
        SetGroup(useNullFrame);
        _connectionVersion = null;
    }

    internal void PrepareOfficialLobby()
    {
        if (!IsSwitching && !PrivateRelayMenu.Enabled && IsNullFrame && Relay && !Relay.OfflineMode &&
            Relay.CurrentRoom == null && Relay.RelayState == RelayConnectionState.Disconnected)
        {
            SetGroup(false);
        }
    }

    private void SetGroup(bool useNullFrame)
    {
        _communityDenial = null;
        LobbyError = null;
        IsNullFrame = useNullFrame;
        Frameworks.SetServerGroup(useNullFrame);
        RestoreContent();
        AddonNotice = null;
        _activeAddons = Array.Empty<AddonRequirement>();
        _activeContent = null;
        Frameworks.Enable(Addons);
        RefreshAddons();
        _roomVersions.Clear();
        _roomContent.Clear();
        _roomNameColors.Clear();
        _listedRooms = _visibleRooms = -1;

        if (Relay)
        {
            Relay._lastRoomList.Clear();
        }
    }

    internal void ApplyVersion(RelayTransport relay)
    {
        Relay = relay;
        _officialVersion ??= relay.GameVersion;
        relay.GameVersion = SelectedVersion;
    }

    private bool IsReady(RelayTransport relay)
    {
        return !IsSwitching && relay.IsConnectedToRelay && _connectionVersion == SelectedVersion &&
            PrivateRelayMenu.Enabled == IsNullFrame && (!IsNullFrame || NullRelay.Client.PlayerHandshake.Verified);
    }

    internal bool CanJoin => IsNullFrame && Relay && !Relay.OfflineMode && Relay.CurrentRoom == null && IsReady(Relay) &&
        !string.IsNullOrWhiteSpace(Relay.LocalIdentity?.Username);

    internal string GetRoomNameColor(string roomId)
    {
        return _roomNameColors.GetValueOrDefault(roomId);
    }

    internal bool UpdateRoom(
        string name,
        int maxPlayers,
        string color,
        JsonObject changes,
        out string error,
        bool? isVisible = null)
    {
        error = "Only the current room host can change this room.";

        RelayRoomInfo current = Relay ? Relay.CurrentRoom : null;
        if (current == null || !Relay.IsRoomHost || !IsReady(Relay))
        {
            return false;
        }

        if (!RoomName.TryParse(name, out var plain, out var display, out error))
        {
            return false;
        }

        if (!IsNullFrame)
        {
            string mode = changes == null ? null : RoomData.Text(changes, "GameMode");
            if (mode == null && RoomData.TryParse(current.RoomData, out var existing))
            {
                mode = RoomData.Text(existing, "GameMode");
            }

            maxPlayers = RoomOptions.OfficialPlayerLimit(mode);
            if (current.PlayerCount > maxPlayers)
            {
                error = $"This mode supports up to {maxPlayers} players. Wait for players to leave before switching.";
                return false;
            }
        }

        int limit = IsNullFrame ? RoomOptions.PlayerLimit : 12;
        if (maxPlayers < Math.Max(1, current.PlayerCount) || maxPlayers > limit)
        {
            error = $"Choose {Math.Max(1, current.PlayerCount)}–{limit} player slots.";
            return false;
        }

        if (!RoomOptions.IsValidColor(color))
        {
            error = "Use a color in #RRGGBB format.";
            return false;
        }

        if (!TryRoomData(current, changes, IsNullFrame
            ? display
            : plain, color, out string data, out FrameworkManifest selected, out error))
        {
            return false;
        }

        return SendRoomUpdate(plain, maxPlayers, isVisible ?? current.IsVisible, data, selected, out error);
    }

    private bool TryRoomData(RelayRoomInfo current, JsonObject changes, string display, string color,
        out string data, out FrameworkManifest selected, out string error)
    {
        data = null;
        selected = null;
        error = null;

        if (!RoomData.TryParse(current.RoomData, out JsonObject properties))
        {
            error = "The current room settings could not be read.";
            return false;
        }

        if (changes != null)
        {
            foreach (var property in changes)
            {
                properties[property.Key] = RoomData.Clone(property.Value);
            }
        }

        properties["Version"] = SelectedVersion;
        if (IsNullFrame)
        {
            if (!MapRooms.Prepare(properties, Content, true, out selected, out error))
            {
                return false;
            }

            RoomRequirements.Publish(properties, Addons, selected);
            properties["DisplayName"] = display;
            properties["NameColor"] = color.ToUpperInvariant();
        }
        else
        {
            error = PrepareOfficialRoom(properties, keepStyle: true);
            if (error != null)
            {
                return false;
            }

            properties["DisplayName"] = display;
        }

        data = properties.ToJsonString(JsonOptions);

        if (Encoding.UTF8.GetByteCount(data) > 1024)
        {
            error = "The formatted room settings exceed the relay limit.";
            return false;
        }

        return true;
    }

    private bool SendRoomUpdate(
        string plain,
        int maxPlayers,
        bool isVisible,
        string data,
        FrameworkManifest selected,
        out string error)
    {
        _editingRoom = true;
        FrameworkManifest previous = _content;
        bool updated = false;

        try
        {
            _content = selected;
            if (Relay.UpdateRoom(plain, maxPlayers, isVisible, data))
            {
                updated = true;
                error = null;
                return true;
            }

            error = "The relay could not accept this update.";
            return false;
        }
        finally
        {
            if (!updated)
            {
                _content = previous;
            }

            _editingRoom = false;
        }
    }

    internal static bool BeforePeerData(RelayTransport relay, int sender, Il2CppSystem.ArraySegment<byte> payload)
    {
        if (!Players.OfficialProfiles.BeforeData(relay, sender, payload))
        {
            return false;
        }

        return relay
            && RelaySource.AllowsGameData(relay.CurrentRoom != null, relay.IsRoomHost, sender, relay.LocalPlayerId);
    }

    internal static void AfterRelayInitialize(RelayTransport __instance) => _instance.ApplyVersion(__instance);

    internal static bool BeforeConnect(RelayTransport __instance)
    {
        RelaySession session = _instance;
        if (!__instance.OfflineMode &&
            (session.IsSwitching || ServerMenu.ControlsRelay && session.AuthenticationFailure.HasValue))
        {
            return false;
        }

        if (!__instance.OfflineMode && session.ConnectionInProgress(__instance))
        {
            session._logger.Msg("Skipped a second lobby connection: one is already connecting or connected.");
            return false;
        }

        session.ApplyVersion(__instance);
        if (__instance.RelayState == RelayConnectionState.Disconnected)
        {
            session.AuthenticationFailure = null;
        }

        return true;
    }

    private bool ConnectionInProgress(RelayTransport relay)
    {
        if (relay.RelayState != RelayConnectionState.Disconnected)
        {
            return true;
        }

        return Relay && Relay.Pointer != relay.Pointer && !Relay.OfflineMode
            && Relay.RelayState != RelayConnectionState.Disconnected;
    }

    internal bool RetryAuthentication()
    {
        RelayAuthResult? failure = AuthenticationFailure;
        AuthenticationFailure = null;
        if (Relay.ConnectToRelay())
        {
            return true;
        }

        AuthenticationFailure = failure;
        return false;
    }

    internal static void BeforeAuthentication(RelayTransport __instance, ClientConnectionStateArgs args)
    {
        if (__instance.OfflineMode || _instance.IsSwitching || args.ConnectionState != LocalConnectionState.Started)
        {
            return;
        }

        _instance.ApplyVersion(__instance);
        _instance.AuthenticationFailure = null;
        _instance._connectionVersion = _instance.SelectedVersion;
    }

    internal static void BeforeAuthenticationResult(RelayTransport __instance, RelayAuthResult result)
    {
        if (__instance != _instance.Relay
            || __instance.OfflineMode
            || _instance.IsSwitching
            || result == RelayAuthResult.Success)
        {
            return;
        }

        _instance.AuthenticationFailure = result;
        _instance._connectionVersion = null;
    }

    internal static void AfterAuthentication(RelayTransport __instance, RelayAuthResult result)
    {
        if (__instance != _instance.Relay || __instance.OfflineMode || _instance.IsSwitching)
        {
            return;
        }

        if (result == RelayAuthResult.Success)
        {
            _instance.AuthenticationFailure = null;
            _instance._logger.Debug($"Relay authenticated. GameVersion: {_instance._connectionVersion}.");
        }
        else
        {
            _instance._logger.Warning($"Relay authentication failed: {result}.");
        }
    }

    private bool PrepareJoin(RoomRequirements requirements, string roomId)
    {
        LastRoomId = roomId;

        if (requirements == null)
        {
            AddonNotice = new AddonNotice(Array.Empty<AddonRequirement>(), Array.Empty<AddonRequirement>(),
                "This room does not publish valid addon requirements. The host must update NullServers.", AddonNoticeKind.Room);
            return false;
        }

        RestoreContent();

        if (requirements.Packs != null)
        {
            _content = FrameworkContent.Create(Props, requirements.Packs).For(requirements.Packs);
        }

        AddonNotice = requirements.Check(Frameworks.Detected, Content, Frameworks.Settings, deferContent: true);
        bool download = AddonNotice != null && Downloads?.Covers(roomId, AddonNotice) == true;

        if (AddonNotice != null && !download)
        {
            if (AddonNotice.Kind == AddonNoticeKind.Content && ContentDownloads.Blocker(AddonNotice) is { } blocker)
            {
                _logger.Debug("Host pack download unavailable: " + blocker);
            }

            return false;
        }

        AddonNotice = null;
        _activeAddons = requirements.Addons;
        _activeContent = requirements.Fingerprint;

        if (requirements.Packs != null && !download)
        {
            return SelectContent(requirements.Packs);
        }

        if (requirements.Map != null)
        {
            Frameworks.Maps?.UseContent(new[] { requirements.Map.Id });
        }

        Frameworks.Enable(requirements.Addons.Where(addon => addon.Id is Dependencies.Modes or Dependencies.Maps));

        return true;
    }

    internal bool PrepareRound(string data)
    {
        if (!IsNullFrame)
        {
            return RoomData.TryParse(
                data,
                out var properties) && RoomData.Text(properties, "Version") == SelectedVersion &&
                PrepareOfficialRoom(properties) == null;
        }

        if (!RoomRequirements.TryRead(data, out var requirements)
            || !requirements.TryRoundContent(Content, out var required))
        {
            ShowAddonError(
                "The next round changes unsupported addon content. Rejoin the room to confirm its requirements.",
                AddonNoticeKind.Room);
            return false;
        }

        FrameworkManifest local = FrameworkContent.Create(Props, required).Select(required);
        AddonNotice = requirements.Check(Frameworks.Detected, local, Frameworks.Settings, Frameworks.Problem);
        if (AddonNotice != null)
        {
            return false;
        }

        try
        {
            Frameworks.Maps?.RestoreContent();
            Frameworks.Maps?.UseContent(required.MapAssets.Select(asset => asset.Id).ToArray());
            Frameworks.Maps?.Enable(requirements.UsesMaps);
            _content = local;
            _activeAddons = requirements.Addons;
            _activeContent = required.Fingerprint;
            return true;
        }
        catch (Exception exception) when (exception is TargetInvocationException
            or InvalidOperationException
            or ArgumentException)
        {
            ShowAddonError(exception.InnerException?.Message ?? exception.Message, AddonNoticeKind.Unavailable);
            return false;
        }
    }

    internal bool SelectContent(FrameworkManifest required)
    {
        RoomRequirements requirements = new(_activeAddons, required.Fingerprint, required);

        if (Frameworks.ContentSelected && Content.Fingerprint == required.Fingerprint)
        {
            AddonNotice = requirements.Check(Frameworks.Detected, Content, Frameworks.Settings, Frameworks.Problem);
            return AddonNotice == null;
        }

        _content = FrameworkContent.Create(Props, required).For(required);
        AddonNotice = requirements.Check(Frameworks.Detected, Content, Frameworks.Settings);

        if (AddonNotice != null)
        {
            return false;
        }

        if (!Frameworks.UseContent(required, out var error))
        {
            ShowAddonError(error, AddonNoticeKind.Unavailable);
            RestoreContent();
            return false;
        }

        Frameworks.Enable(_activeAddons);
        _content = FrameworkContent.Create(Props).For(required) with
        {
            Props = _content.Props
        };
        AddonNotice = requirements.Check(Frameworks.Detected, Content, Frameworks.Settings, Frameworks.Problem);

        if (AddonNotice != null)
        {
            RestoreContent();
            return false;
        }

        Scene scene = SceneManager.GetActiveScene();

        if (Relay && Relay.CurrentRoom != null && scene.name is not "MainMenu" and not "Updater")
        {
            try
            {
                Frameworks.Weapons?.ReloadContent(scene.buildIndex, scene.name);
                Frameworks.NPCs?.ReloadContent(scene.buildIndex, scene.name);

                foreach (SyncCustomization customization in UnityEngine.Object.FindObjectsOfType<SyncCustomization>())
                {
                    if (Frameworks.Customization?.Enabled == true)
                    {
                        Frameworks.Customization.Call<object>(
                            Frameworks.Customization.Core,
                            "InstantiateInGameCustomization",
                            customization);
                    }
                }

                AddonNotice = requirements.Check(Frameworks.Detected, Content, Frameworks.Settings, Frameworks.Problem);
            }
            catch (Exception exception) when (exception is TargetInvocationException or InvalidOperationException)
            {
                ShowAddonError(exception.InnerException?.Message ?? exception.Message, AddonNoticeKind.Unavailable);
            }

            if (AddonNotice != null)
            {
                RestoreContent();
                return false;
            }
        }

        return true;
    }

    internal void RestoreContent()
    {
        Frameworks.RestoreContent();
        Frameworks.Enable(Addons);
        RefreshAddons();
    }

    internal bool SetAddonEnabled(string id, bool enabled, out string error)
    {
        if (Relay && Relay.CurrentRoom != null)
        {
            error = "Leave the current room before changing addons.";
            return false;
        }

        RestoreContent();

        if (!Frameworks.Settings.SetEnabled(id, enabled, out error))
        {
            return false;
        }

        Frameworks.Enable(Addons);
        RefreshAddons();

        return true;
    }

    private static string ReadRoomVersion(string roomData)
    {
        if (string.IsNullOrWhiteSpace(roomData))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(roomData);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("Version", out var version) &&
                version.ValueKind == JsonValueKind.String
                ? version.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal bool MatchesContent(FrameworkManifest content) => content.Fingerprint == _activeContent;

    internal void ShowAddonError(
        string error,
        AddonNoticeKind kind = AddonNoticeKind.Content,
        FrameworkManifest required = null)
    {
        AddonNotice = new AddonNotice(_activeAddons, Array.Empty<AddonRequirement>(), error, kind,
            required?.PackDifferences(Content.For(required)));
    }

    internal static bool BeforeRoomList(
        RelayTransport __instance,
        ref Il2CppSystem.Collections.Generic.IReadOnlyList<RelayRoomInfo> list)
    {
        if (__instance.OfflineMode)
        {
            return true;
        }

        if (!_instance.IsReady(__instance))
        {
            return false;
        }

        Il2CppSystem.Collections.Generic.List<RelayRoomInfo> rooms = new();
        int count = list.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<RelayRoomInfo>>().Count;

        List<LobbyRoom> directory = new(count);
        for (int i = 0; i < count; i++)
        {
            RelayRoomInfo room = list[i];
            if (room != null)
            {
                directory.Add(new LobbyRoom(
                    room.Id,
                    room.Name,
                    room.RoomData,
                    room.PlayerCount,
                    room.MaxPlayers,
                    room.IsVisible));
            }
        }

        _instance.Directory.Replace(
            _instance.IsNullFrame ? LobbyGroup.Nullframe : LobbyGroup.ZeoWorks,
            directory,
            _instance.OfficialVersion);
        _instance._roomVersions.Clear();
        _instance._roomContent.Clear();
        _instance._roomNameColors.Clear();

        for (int i = 0; i < count; i++)
        {
            RelayRoomInfo room = list[i];
            string version = ReadRoomVersion(room.RoomData);

            _instance._roomVersions[room.Id] = version;
            RoomRequirements.TryRead(room.RoomData, out var requirements);
            _instance._roomContent[room.Id] = requirements;

            if (version != _instance.SelectedVersion)
            {
                continue;
            }

            rooms.Add(room);
            _instance._roomNameColors[room.Id] = RoomOptions.ReadNameColor(room.RoomData);
        }

        if (_instance._listedRooms != count || _instance._visibleRooms != rooms.Count)
        {
            _instance._logger.Debug($"Room list: {rooms.Count}/{count} rooms match {_instance.SelectedVersion}.");
        }

        _instance._listedRooms = count;
        _instance._visibleRooms = rooms.Count;

        list = rooms.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<RelayRoomInfo>>();

        return true;
    }

    internal static bool BeforeRoomSettings(
        RelayTransport __instance,
        ref string name,
        ref int maxPlayers,
        ref string roomData,
        ref bool __result)
    {
        if (__instance.OfflineMode)
        {
            return true;
        }

        if (!_instance.CheckCommunity(__instance))
        {
            __result = false;
            return false;
        }

        string error = _instance.IsReady(__instance)
            ? _instance.PrepareRoomSettings(__instance, ref name, ref maxPlayers, ref roomData)
            : "Room action blocked: the selected server group is not connected.";
        if (error == null)
        {
            return true;
        }

        __result = false;
        _instance._logger.Warning(error);
        return false;
    }

    private string PrepareRoomSettings(RelayTransport relay, ref string name, ref int maxPlayers, ref string roomData)
    {
        if (!RoomData.TryParse(roomData, out JsonObject properties))
        {
            return "Room action blocked: the room settings are not a JSON object.";
        }

        properties["Version"] = SelectedVersion;
        string error = IsNullFrame
            ? PrepareNullFrameRoom(relay, properties, ref name, ref maxPlayers)
            : PrepareOfficialRoom(properties, _editingRoom);
        if (error != null)
        {
            return error;
        }

        if (!IsNullFrame)
        {
            maxPlayers = RoomOptions.OfficialPlayerLimit(RoomData.Text(properties, "GameMode"));
            if (relay.CurrentRoom is { } current && current.PlayerCount > maxPlayers)
            {
                return $"This mode supports up to {maxPlayers} players. Wait for players to leave before switching.";
            }
        }

        roomData = properties.ToJsonString(JsonOptions);
        if (Encoding.UTF8.GetByteCount(roomData) > 1024)
        {
            return "Room settings exceed the relay limit, including the required content signature.";
        }

        if (IsNullFrame && relay.CurrentRoom == null)
        {
            _logger.Msg("Creating NullFrame room. Requested slots: "
                + maxPlayers
                + "; Mode: "
                + RoomData.Text(properties, "GameMode"));
        }

        return null;
    }

    private static string PrepareOfficialRoom(JsonObject properties, bool keepStyle = false)
    {
        if (properties.ContainsKey("CustomMode"))
        {
            return "Custom game modes are available on NullFrame servers only.";
        }

        if (MapRooms.Find(RoomData.Text(properties, "MapName")) != null)
        {
            return "Custom maps are available on NullFrame servers only.";
        }

        properties.Remove("CustomMap");
        properties.Remove("Content");
        properties.Remove("Addons");
        properties.Remove("Packs");

        if (!keepStyle)
        {
            properties.Remove("NameColor");
            properties.Remove("DisplayName");
        }

        return null;
    }

    private string PrepareNullFrameRoom(
        RelayTransport relay,
        JsonObject properties,
        ref string name,
        ref int maxPlayers)
    {
        if (HoldRoomClosed)
        {
            properties["IsOpen"] = false;
        }

        RelayRoomInfo current = relay.CurrentRoom;
        if (current == null)
        {
            string contentError = CheckNewRoomContent(properties);
            if (contentError != null)
            {
                return contentError;
            }
        }

        _activeAddons = Addons;
        _activeContent = ContentHash;
        Frameworks.Enable(Addons);

        if (!_editingRoom)
        {
            string nameError = ApplyRoomIdentity(current, properties, ref name, ref maxPlayers);
            if (nameError != null)
            {
                return nameError;
            }
        }

        string hostName = NullRelay.Client.PlayerHandshake.Verified ? NullRelay.Client.PlayerHandshake.Nickname : null;
        if (!string.IsNullOrWhiteSpace(hostName))
        {
            properties["HostName"] = hostName.Trim();
        }

        if (current != null && RoomData.TryParse(current.RoomData, out JsonObject previous))
        {
            RoomData.CopyMissing(properties, previous);
        }

        if (!MapRooms.Prepare(properties, Content, current != null, out var selected, out string mapError))
        {
            return mapError;
        }

        _content = selected;
        RoomRequirements.Publish(properties, Addons, Content);
        return null;
    }

    private string CheckNewRoomContent(JsonObject properties)
    {
        RestoreContent();
        Props?.LoadPropPacks();
        FrameworkAsset[] props = Props?.PropsForHost();
        _content = _content with
        {
            Props = props is { Length: > 0 } ? props : null
        };
        if (!MapRooms.Prepare(properties, Content, false, out var selected, out string mapError))
        {
            AddonNotice = new AddonNotice(
                Addons,
                Array.Empty<AddonRequirement>(),
                mapError,
                AddonNoticeKind.Unavailable);
            return "Room creation blocked: " + mapError;
        }

        _content = selected;
        RoomRequirements requirements = new(Addons, ContentHash, Content);
        AddonNotice = requirements.Check(Frameworks.Detected, Content, Frameworks.Settings, Frameworks.Problem);

        return AddonNotice == null ? null : "Room creation blocked: " + AddonNotice.Error;
    }

    private string ApplyRoomIdentity(RelayRoomInfo current, JsonObject properties, ref string name, ref int maxPlayers)
    {
        maxPlayers = Math.Clamp(current?.MaxPlayers ?? _options.MaxPlayers, 1, RoomOptions.PlayerLimit);
        properties["Guests"] = current == null ? _options.AllowGuests : RoomOptions.ReadGuests(current.RoomData);
        properties["NameColor"] = current == null
            ? _options.NameColor
            : RoomOptions.ReadNameColor(current.RoomData) ?? _options.NameColor;

        if (current != null)
        {
            name = current.Name;
            properties["DisplayName"] = RoomName.ReadDisplay(current.RoomData, current.Name);
            return null;
        }

        if (_options.DisplayName == null)
        {
            return null;
        }

        if (!RoomName.TryParse(_options.DisplayName, out string plain, out string display, out string error))
        {
            return error;
        }

        name = plain;
        properties["DisplayName"] = display;
        return null;
    }

    internal static bool BeforeJoinRoom(RelayTransport __instance, string roomId, ref bool __result)
    {
        if (__instance.OfflineMode)
        {
            return true;
        }

        if (!_instance.CheckCommunity(__instance))
        {
            __result = false;
            return false;
        }

        if (_instance.IsReady(__instance) &&
            !string.IsNullOrEmpty(roomId) &&
            (!_instance._roomVersions.TryGetValue(roomId, out var version) || version == _instance.SelectedVersion))
        {
            if (!_instance.IsNullFrame
                || _instance.PrepareJoin(_instance._roomContent.GetValueOrDefault(roomId), roomId))
            {
                return true;
            }
        }

        __result = false;
        string detail = _instance.AddonNotice is { } notice
            ? notice.Error ?? "Missing addon DLLs: " + string.Join(", ", notice.Missing.Select(addon => addon.Id))
            : "The selected server group is not connected or the room version differs.";
        _instance._logger.Warning("Join blocked: " + detail);

        return false;
    }

    internal static bool BeforeBootstrapJoin(string __0, ref bool __result)
    {
        RelayTransport relay = _instance.Relay;
        if (!relay || relay.OfflineMode || !_instance.IsNullFrame || relay.CurrentRoom != null)
        {
            return true;
        }

        if (BeforeJoinRoom(relay, __0, ref __result))
        {
            return true;
        }

        _instance.RestoreContent();
        __result = false;
        return false;
    }

    internal static void AfterJoinRoom(bool __result)
    {
        if (!__result)
        {
            _instance.RestoreContent();
        }
    }

    internal static void AfterJoinRoomFailed(RelayRoomResult result)
    {
        _instance.JoinFailure = result;
        _instance.LobbyError = NullRelay.Client.PlayerHandshake.AccountRequired
            ? NullRelay.Client.PlayerHandshake.Error
            : "Cannot join this room: " + result + ".";
        _instance._logger.Warning("Relay rejected room join: " + result + ".");
        _instance.RestoreContent();
    }

    internal static bool BeforeRoomJoined(RelayTransport __instance, RelayRoomInfo info)
    {
        if (__instance.OfflineMode)
        {
            return true;
        }

        if (!_instance.CheckCommunity(__instance))
        {
            __instance.StopConnection(false);
            return false;
        }

        if (_instance.LookingUpRoom)
        {
            LobbyDirectory found = new();
            found.Replace(_instance.IsNullFrame ? LobbyGroup.Nullframe : LobbyGroup.ZeoWorks, [new LobbyRoom(
                info.Id,
                info.Name,
                info.RoomData,
                Math.Min(info.PlayerCount, info.MaxPlayers - 1),
                info.MaxPlayers,
                true)],
                _instance.OfficialVersion);
            _instance.LookupResult = found.Rooms.FirstOrDefault();

            if (_instance.LookupResult == null)
            {
                _instance.LobbyError = "This room uses an unsupported game version or invalid settings.";
            }

            __instance._relay.SendLeaveRoom();
            return false;
        }

        RoomRequirements.TryRead(info.RoomData, out var requirements);

        if (_instance.IsReady(__instance) &&
            ReadRoomVersion(info.RoomData) == _instance.SelectedVersion &&
            info.MaxPlayers >= 1 &&
            info.MaxPlayers <= (_instance.IsNullFrame ? RoomOptions.PlayerLimit : 12) &&
            (!_instance.IsNullFrame || _instance.PrepareJoin(requirements, info.Id)))
        {
            return true;
        }

        __instance.StopConnection(false);
        _instance.ReportLobbyError("This room uses a different game version or unsupported settings.");
        _instance._logger.Warning("Join cancelled: the room requirements or selected server group changed.");

        return false;
    }

    internal static void AfterRoomCreated(RelayRoomInfo info)
    {
        if (!_instance.IsNullFrame)
        {
            return;
        }

        string color = RoomOptions.ReadNameColor(info.RoomData);
        _instance._roomNameColors[info.Id] = color;
        _instance._logger.Msg($"NullFrame Servers room created. Id: {info.Id}; Players: {info.PlayerCount}/{info.MaxPlayers}; NameColor: {color ?? "none"}.");
    }

    internal static void AfterRoomUpdated(RelayRoomInfo info)
    {
        string color = RoomOptions.ReadNameColor(info.RoomData);
        _instance._roomNameColors[info.Id] = color;
        _instance._logger.Debug($"NullFrame Servers room updated. Players: {info.PlayerCount}/{info.MaxPlayers}; NameColor: {color ?? "none"}.");
    }

    internal static void AfterCreateRoomFailed(RelayRoomResult result)
    {
        if (!_instance.IsNullFrame)
        {
            return;
        }

        _instance._logger.Warning($"NullFrame Servers room creation failed: {result}.");
    }

    internal static void AfterRoomLeft(RelayTransport __instance, RelayRoomLeaveReason reason)
    {
        RelaySession instance = _instance;
        instance.RestoreContent();

        if (reason != RelayRoomLeaveReason.Requested)
        {
            instance._logger.Warning($"Left the relay room: {reason}; relay disconnect reason: {__instance.LastRelayDisconnectReason}.");
        }

        if (__instance != instance.Relay || instance.IsSwitching || instance._returningToMenu ||
            (reason != RelayRoomLeaveReason.Kicked && reason != RelayRoomLeaveReason.KickedByModerator))
        {
            return;
        }

        instance.RemovedFromRoom?.Invoke(reason);
        if (!instance.IsNullFrame)
        {
            return;
        }

        instance._returningToMenu = true;
        MelonCoroutines.Start(instance.ReturnToMenu(__instance, __instance.CurrentRoom?.Id));
    }

    private IEnumerator ReturnToMenu(RelayTransport relay, string removedRoomId)
    {
        bool Cancelled() => IsSwitching ||
                            Relay != relay ||
                            !relay ||
                            (relay.CurrentRoom != null && relay.CurrentRoom.Id != removedRoomId);

        try
        {
            yield return null;

            if (Cancelled())
            {
                yield break;
            }

            NetBootstrap bootstrap = NetBootstrap.Current;
            if (!bootstrap)
            {
                yield break;
            }

            NetworkManager manager = bootstrap.Network;
            string menuScene = bootstrap._menuScene;
            bootstrap.PendingScene = menuScene;
            bootstrap.GGKEKAAMMDF = null;

            if (manager.ClientManager.Started)
            {
                manager.ClientManager.StopConnection();
            }

            if (relay)
            {
                relay.DisconnectFromRelay();
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (manager &&
                (manager.ClientManager.Started || manager.SceneManager.IteratingQueue) &&
                Time.realtimeSinceStartup < deadline)
            {
                if (Cancelled())
                {
                    yield break;
                }

                yield return null;
            }

            yield return null;

            if (Cancelled())
            {
                yield break;
            }

            if (SceneManager.GetActiveScene().name != menuScene)
            {
                SceneManager.LoadScene(menuScene);
            }

            _logger.Msg("Removed from the room. Returned to the main menu.");
        }
        finally
        {
            _returningToMenu = false;
        }
    }

    internal static bool BeforeRoomCompatibility(RelayRoomInfo __0, RoomProperties __1, ref bool __result)
    {
        if (_instance.Relay && _instance.Relay.OfflineMode)
        {
            return true;
        }

        __result = __0.MaxPlayers >= 1 &&
            __0.MaxPlayers <= (_instance.IsNullFrame ? RoomOptions.PlayerLimit : 12) &&
            !string.IsNullOrEmpty(__1.MapName) &&
            (Application.CanStreamedLevelBeLoaded(__1.MapName) || _instance.IsNullFrame &&
                _instance._roomContent.GetValueOrDefault(__0.Id) is { UsesMaps: true }) &&
            __1.Version == _instance.SelectedVersion &&
            __1.IsOpen;

        return false;
    }
}
