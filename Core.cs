using MelonLoader;
using NullServers.Additional;
using NullServers.Content;
using NullServers.Customization;
using NullServers.Network;
using NullServers.Players;
using NullServers.Room;
using NullServers.Sandbox;
using NullServers.Server;
using NullServers.UI;
using NullServers.Voice;
using UnityEngine.SceneManagement;

[assembly: MelonInfo(
    typeof(NullServers.Core),
    "NullServers",
    "0.1.0",
    "NullFrame Collective",
    "https://github.com/Nullframe-Collective/NullServers-ST3")]
[assembly: MelonOptionalDependencies(
    "CustomWeaponsFramework",
    "CustomPlayerCustomization",
    "CustomNPCFramework",
    "CustomGameModesFramework",
    "CustomMapsFramework")]
[assembly: MelonPriority(100)]
[assembly: MelonGame("ZeoWorks", "Slendytubbies 3")]
[assembly: MelonColor(8, 115, 115, 115)]
[assembly: HarmonyDontPatchAll]

namespace NullServers;

public class Core : MelonMod
{
    private PlayerProfiles _profiles;
    private FrameworkCompatibility _compatibility;
    private JoinNotices _joinNotices;
    private AddonMenu _addons;
    private ProfileMenu _profileMenu;
    private ServerControl _serverControl;
    private ServerSettings _serverSettings;
    private PauseMenu _pauseMenu;
    private LiveAppearance _appearance;
    private AppearanceMenu _appearanceMenu;
    private SandboxWorld _sandboxWorld;
    private SandboxMenu _sandboxMenu;
    private ServerMenu _serverMenu;
    private ModUpdater _updater;
    private ClientShortcuts _clientShortcuts;
    private readonly LobbySettings _lobbySettings = new();
    private MenuBackground _menuBackground;
    private MenuMusic _menuMusic;
    private MenuCharacterRotation _menuCharacter;
    private RoomCustomization _roomCustomization;
    private PlayerList _playerList;
    private RelaySession _session;
    private CommunityMenu _community;
    private ContentDownloads _downloads;
    private ContentServer _contentServer;
    private DownloadPanel _downloadPanel;
    private VersionLabel _versionLabel;
    private CreditsText _creditsText;
    private VoiceRelay _voice;
    private VoiceIndicators _voiceIndicators;
    private VoiceSettingsEntry _voiceSettings;
    private PhotoMode _photo;
    private ChatPanel _chat;
    private ChatLogMenu _chatLog;

    public override void OnEarlyInitializeMelon()
    {
        string userData = MelonLoader.Utils.MelonEnvironment.UserDataDirectory;
        string[] localFolders = ["NullFrame/Props", "NullFrame/Music", "NullFrame/SavedBuildings"];
        foreach (string folder in localFolders)
        {
            ContentFolders.MoveLegacy(userData, folder, LoggerInstance.Warning);
        }

        foreach (var (addon, folders) in new (string, string[])[]
        {
            (Dependencies.Weapons, ["CustomWeapons", "CustomWeaponsFramework"]),
            (Dependencies.Customization, ["CustomCustomization", "CustomPlayerCustomization"]),
            (Dependencies.NPCs, ["CustomNPCs"]),
            (Dependencies.Maps, ["CustomMaps"])
        })
        {
            bool updated = MelonBase.RegisteredMelons.Any(mod => mod.Info.Name == addon &&
                mod.MelonAssembly?.Assembly?.GetType(addon + ".Core")?.GetProperty("ContentDirectory") != null);
            if (!updated)
            {
                continue;
            }

            foreach (string folder in folders)
            {
                ContentFolders.MoveLegacy(userData, folder, LoggerInstance.Warning);
            }
        }
    }

    public override void OnInitializeMelon()
    {
        NullRelay.Client.Core.Enabled = false;
        NullRelay.Client.Core.Initialize(HarmonyInstance);

        Frameworks.Initialize(HarmonyInstance, LoggerInstance);

        RoomOptions options = new();
        RelaySession session = new(options, LoggerInstance);
        _session = session;
        _community = new CommunityMenu(session, LoggerInstance, Info.Version);
        _updater = new ModUpdater(LoggerInstance, () => _community?.Visible == true);
        session.RefreshAddons();
        ColorPicker picker = new();

        _addons = new AddonMenu(session);
        _menuBackground = new MenuBackground();
        _menuMusic = new MenuMusic();
        _menuCharacter = new MenuCharacterRotation();

        _profiles = new PlayerProfiles(session, LoggerInstance);
        _compatibility = new FrameworkCompatibility(session, _profiles, LoggerInstance);
        _joinNotices = new JoinNotices(session, _compatibility);
        _profileMenu = new ProfileMenu(session, _profiles, picker);
        _serverControl = new ServerControl(session, _profiles, LoggerInstance);
        _pauseMenu = new PauseMenu(session);
        _serverSettings = new ServerSettings(_serverControl, _pauseMenu);
        _appearance = new LiveAppearance(session, _profiles, LoggerInstance);
        _appearanceMenu = new AppearanceMenu(_pauseMenu, _appearance, _profiles);
        _sandboxWorld = new SandboxWorld(_serverControl, _profiles, session);
        session.Props = _sandboxWorld.Assets;
        _sandboxMenu = new SandboxMenu(_sandboxWorld);
        _photo = new PhotoMode(_sandboxWorld);
        _chat = new ChatPanel(session, _serverControl, _profiles);
        _chatLog = new ChatLogMenu(_pauseMenu, _chat.Log);
        _serverMenu = new ServerMenu(LoggerInstance, session, _community, _profiles);
        _clientShortcuts = new ClientShortcuts(session, _serverMenu);
        _roomCustomization = new RoomCustomization(session, options, picker);
        _playerList = new PlayerList(session, _profiles);

        _downloads = new ContentDownloads(session, _profiles, LoggerInstance);
        session.Downloads = _downloads;
        _compatibility.Downloads = _downloads;
        _contentServer = new ContentServer(session, _serverControl, _profiles);
        _downloadPanel = new DownloadPanel(_downloads, _pauseMenu);
        _versionLabel = new VersionLabel(Info.Version);
        _creditsText = new CreditsText();
        _voice = new VoiceRelay(session, _profiles, _serverControl);
        _voiceIndicators = new VoiceIndicators();
        _voiceSettings = new VoiceSettingsEntry();

        FrameRateControl.Configure(ClientPreferences.MaxFPS);
        HarmonyInstance.PatchAll(typeof(Core).Assembly);
        FrameRateControl.Apply();
        string frameRate = ClientPreferences.MaxFPS switch
        {
            -1 => "game settings",
            0 => "unlimited",
            var maximum => maximum + " FPS"
        };
        LoggerInstance.Msg("Frame rate: " + frameRate + " (NullframeConfig.json).");

        LoggerInstance.Msg($"Initialized. NullFrame GameVersion: {RelaySession.NullFrameGameVersion}.");
        LoggerInstance.Msg("Servers: ZeoWorks and the Nullframe relay in one lobby.");
    }

    public override void OnUpdate()
    {
        NullRelay.Client.ModeratorPanel.Update();
        PrivateRelayMenu.Update();
        _community?.Update();
        _serverMenu?.Update();
        _updater?.Update();
        _clientShortcuts?.Update();
        _lobbySettings.Update();
        _menuBackground?.Update();
        _menuMusic?.Update();
        _addons?.Update();
        _profiles?.Update();
        _compatibility?.Update();
        _joinNotices?.Update();
        _downloads?.Update();
        _contentServer?.Update();
        _serverControl?.Update();
        _appearance?.Update();
        _pauseMenu?.Update();
        _serverSettings?.Update();
        _appearanceMenu?.Update();
        _sandboxWorld?.Update();
        _sandboxMenu?.Update();
        _downloadPanel?.Update();
        _versionLabel?.Update();
        _creditsText?.Update();
        _voice?.Update();
        _voiceIndicators?.Update();
        _voiceSettings?.Update();
        _photo?.Update();
        _chat?.Update();
        _chatLog?.Update();
    }

    public override void OnGUI()
    {
        if (!PhotoMode.Hidden)
        {
            _chat?.Draw();
            _voiceIndicators?.Draw();
            _clientShortcuts?.Draw();
        }
        else if (PhotoMode.KeepNames)
        {
            _chat?.DrawNames();
        }
    }

    public override void OnLateUpdate()
    {
        try
        {
            NullRelay.Client.ModeratorPanel.LateUpdate();

            _menuCharacter?.Update();
            _menuBackground?.LateUpdate(_menuCharacter?.Visible == true);
            _sandboxWorld?.LateUpdate();
            _sandboxWorld?.Ragdolls.LateUpdate();
            _sandboxWorld?.Hands.LateUpdate();
            _sandboxWorld?.Living.LateUpdate();
        }
        finally
        {
            FrameRateControl.Apply();
            _sandboxMenu?.LateUpdate();
        }
    }

    public override void OnFixedUpdate() => _sandboxWorld?.Hands.FixedUpdate();

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        if (sceneName == "MainMenu")
        {
            BindMainMenu();
            Game.MovementAllowance.Reset();
        }

        if (sceneName is "MainMenu" or "Updater")
        {
            Frameworks.RestoreContent();
            Frameworks.Enable(Frameworks.Selected);
        }
    }

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (sceneName == "MainMenu")
        {
            BindMainMenu();
        }
    }

    public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
    {
        if (sceneName != "MainMenu")
        {
            return;
        }

        _menuBackground?.Dispose();
        _menuMusic?.Dispose();
    }

    private void BindMainMenu()
    {
        if (_menuBackground == null || _menuMusic == null)
        {
            return;
        }

        _lobbySettings.Bind(SceneManager.GetSceneByName("MainMenu"), _menuBackground, _menuMusic);
        _addons?.Bind();
    }

    public override void OnApplicationQuit()
    {
        _menuBackground?.Dispose();
        _menuMusic?.Dispose();
        _menuCharacter?.Reset();
        _photo?.Dispose();
        _chat?.Dispose();
        _sandboxWorld?.Music.Clear();
        _community?.Dispose();
        _downloads?.Reset();
        _session?.Blacklist.Dispose();
        Frameworks.RestoreContent();
        _addons?.Dispose();
        _sandboxWorld?.Hands.Dispose();
        _profileMenu?.Commit();
        MenuUi.Dispose();
    }
}
