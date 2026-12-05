using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using MelonLoader;
using MelonLoader.Utils;
using NullRelay.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed class ModUpdater
{
    private static readonly Color Backdrop = new(0f, 0f, 0f, 0.82f);
    private static readonly Color Window = new(0.035f, 0.04f, 0.055f, 0.98f);
    private static readonly Color Header = new(0.16f, 0.045f, 0.055f, 1f);
    private static readonly Color Accent = new(0.75f, 0.25f, 0.28f, 1f);
    private static ModUpdater _instance;

    private readonly MelonLogger.Instance _logger;
    private readonly Func<bool> _blocked;
    private readonly object _gate = new();
    private Task<List<UpdatePackage>> _check;
    private Task _download;
    private List<UpdatePackage> _outdated = new();
    private float _nextCheck;
    private bool _checked;
    private bool _dismissed;
    private bool _staged;
    private string _progress = "";
    private string _error;
    private string _shown;
    private RectTransform _root;
    private RectTransform _panel;
    private GameUi _ui;

    internal ModUpdater(MelonLogger.Instance logger, Func<bool> blocked)
    {
        _instance = this;
        _logger = logger;
        _blocked = blocked;
        InstallPlugin();
        RemoveReplaced(MelonEnvironment.ModsDirectory);
        RemoveReplaced(MelonEnvironment.PluginsDirectory);
    }

    private static void RemoveReplaced(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (string file in Directory.GetFiles(folder, "*.dll.old"))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static string StagingFolder => Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "Updates");

    internal static bool RequiredPending => _instance != null && !_instance._staged && _instance._outdated.Any(p => p.Required)
        && !Developer && !NullRelay.Client.PlayerHandshake.SignedIn;

    private static string DeveloperFile => Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "any-build.txt");

    private static string _developerLogin;

    internal static bool Developer
    {
        get
        {
            if (NullRelay.Client.PlayerHandshake.Verified && !NullRelay.Client.PlayerHandshake.Guest)
            {
                return NullRelay.Client.PlayerHandshake.HasPermission(RolePermission.AnyBuild);
            }

            string login = NullRelay.Client.PlayerHandshake.SignedInLogin;
            return login.Length > 0 && login == DeveloperLogin();
        }
    }

    private static string DeveloperLogin()
    {
        if (_developerLogin == null)
        {
            try
            {
                _developerLogin = File.Exists(DeveloperFile) ? File.ReadAllText(DeveloperFile).Trim() : "";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _developerLogin = "";
            }
        }

        return _developerLogin;
    }

    private static void RememberDeveloper()
    {
        if (!NullRelay.Client.PlayerHandshake.Verified || NullRelay.Client.PlayerHandshake.Guest)
        {
            return;
        }

        string login = NullRelay.Client.PlayerHandshake.Login;
        bool allowed = NullRelay.Client.PlayerHandshake.HasPermission(RolePermission.AnyBuild);
        string remembered = DeveloperLogin();
        if (allowed == (remembered == login))
        {
            return;
        }

        try
        {
            if (allowed)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DeveloperFile));
                File.WriteAllText(DeveloperFile, login);
                _developerLogin = login;
            }
            else if (remembered.Length > 0)
            {
                File.Delete(DeveloperFile);
                _developerLogin = "";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal static bool Visible => _instance?._root && _instance._root.gameObject.activeSelf;

    internal static void Show()
    {
        if (_instance != null)
        {
            _instance._dismissed = false;
        }
    }

    private void InstallPlugin()
    {
        string target = Path.Combine(MelonEnvironment.PluginsDirectory, "NullUpdater.dll");
        try
        {
            if (File.Exists(target))
            {
                return;
            }

            using Stream stream = typeof(ModUpdater).Assembly.GetManifestResourceStream("NullServers.NullUpdater.dll");
            if (stream == null)
            {
                return;
            }

            Directory.CreateDirectory(MelonEnvironment.PluginsDirectory);
            using (FileStream file = File.Create(target))
            {
                stream.CopyTo(file);
            }

            _logger.Msg("Installed the NullUpdater plugin. It installs NullServers updates when the game starts.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.Warning("Could not install the NullUpdater plugin: " + e.Message);
        }
    }

    internal void Update()
    {
        if (SceneManager.GetActiveScene().name != "MainMenu")
        {
            Hide();
            return;
        }

        if (_check == null && !_checked && Time.unscaledTime >= _nextCheck)
        {
            StartCheck();
        }

        if (_check is { IsCompleted: true })
        {
            FinishCheck();
        }

        RememberDeveloper();
        bool wanted = (_outdated.Count > 0 && !Developer || _download != null) && !_dismissed && !_blocked() && !AccountMenu.CoversGameMenu;
        if (wanted && !Visible)
        {
            Open();
        }
        else if (!wanted && Visible)
        {
            Hide();
        }

        if (Visible)
        {
            string state = StateKey();
            if (state != _shown)
            {
                Build();
            }
        }
    }

    private void StartCheck()
    {
        NullRelay.Client.ClientSettings settings = NullRelay.Client.Core.Settings;
        if (settings == null)
        {
            _checked = true;
            return;
        }

        string address = settings.Address;
        int port = settings.Port;
        string key = settings.ServerPublicKey;
        _check = Task.Run(() =>
        {
            List<UpdatePackage> outdated = new();
            foreach (UpdatePackage package in NullRelay.Client.UpdateClient.FetchPackages(address, port, key))
            {
                string local = LocalPath(package);
                bool installed = File.Exists(local);
                if (!installed && package.Name != "NullServers")
                {
                    continue;
                }

                if (!installed || !Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(local)))
                    .Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    outdated.Add(package);
                }
            }

            return outdated;
        });
    }

    private void FinishCheck()
    {
        Task<List<UpdatePackage>> check = _check;
        _check = null;
        if (check.IsFaulted)
        {
            _nextCheck = Time.unscaledTime + 60f;
            _logger.Warning("Update check failed: " + check.Exception?.GetBaseException().Message);
            return;
        }

        _checked = true;
        _outdated = check.Result;
        if (_outdated.Count > 0)
        {
            _logger.Msg("Updates available: " + string.Join(", ", _outdated.Select(p => p.Name + " " + p.Version)) + ".");
        }
    }

    private static string LocalPath(UpdatePackage package) => Path.Combine(
        package.Target == "Plugins" ? MelonEnvironment.PluginsDirectory : MelonEnvironment.ModsDirectory,
        package.Name + ".dll");

    private void StartDownload()
    {
        if (_download != null && !_download.IsCompleted)
        {
            return;
        }

        NullRelay.Client.ClientSettings settings = NullRelay.Client.Core.Settings;
        List<UpdatePackage> packages = _outdated.ToList();
        _error = null;
        _download = Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(StagingFolder);
                foreach (UpdatePackage package in packages)
                {
                    byte[] data = NullRelay.Client.UpdateClient.Download(settings.Address, settings.Port, package, (done, total) =>
                    {
                        lock (_gate)
                        {
                            _progress = package.Name + ": " + done * 100 / Math.Max(1, total) + "%";
                        }
                    }, CancellationToken.None);
                    File.WriteAllBytes(Path.Combine(StagingFolder, package.Name + ".dll"), data);
                }

                string pending = Path.Combine(StagingFolder, "pending.json");
                string temporary = pending + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(packages));
                File.Move(temporary, pending, true);
                _staged = true;
            }
            catch (Exception e)
            {
                lock (_gate)
                {
                    _error = e.Message;
                }
            }
        });
    }

    private const string RelaunchScript =
        "Wait-Process -Id $env:NF_RESTART_PID -Timeout 120 -ErrorAction SilentlyContinue; "
        + "if ($env:NF_RESTART_ARGS) { Start-Process -FilePath $env:NF_RESTART_EXE -WorkingDirectory $env:NF_RESTART_DIR -ArgumentList $env:NF_RESTART_ARGS } "
        + "else { Start-Process -FilePath $env:NF_RESTART_EXE -WorkingDirectory $env:NF_RESTART_DIR }";

    private void Restart()
    {
        string arguments = string.Join(" ", Environment.GetCommandLineArgs().Skip(1).Select(argument =>
            argument.Contains(' ') || argument.Contains('"') ? "\"" + argument.Replace("\"", "\\\"") + "\"" : argument));
        ProcessStartInfo relaunch = new("powershell.exe",
            "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + RelaunchScript + "\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        relaunch.Environment["NF_RESTART_PID"] = Environment.ProcessId.ToString();
        relaunch.Environment["NF_RESTART_EXE"] = Environment.ProcessPath!;
        relaunch.Environment["NF_RESTART_DIR"] = Directory.GetCurrentDirectory();
        relaunch.Environment["NF_RESTART_ARGS"] = arguments;
        try
        {
            Process.Start(relaunch);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _logger.Warning("Could not restart the game: " + e.Message);
            lock (_gate)
            {
                _error = "Close the game and start it again to install the update.";
            }

            return;
        }

        Application.Quit();
    }

    private string StateKey()
    {
        lock (_gate)
        {
            return (_staged ? "staged" : _download is { IsCompleted: false } ? "downloading:" + _progress : "offer") + "|" + _error;
        }
    }

    private void Open()
    {
        if (!_root)
        {
            Button template = AddonMenu.MenuTemplate(true);
            if (!template)
            {
                return;
            }

            GameObject target = new("NullFrameUpdates");
            _root = GameUi.Add<RectTransform>(target);
            Canvas canvas = GameUi.Add<Canvas>(target);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1150;
            CanvasScaler scaler = GameUi.Add<CanvasScaler>(target);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            GameUi.Add<GraphicRaycaster>(target);
            _ui = new GameUi(template, 1f);

            _ui.Image(_root, Backdrop);
            RectTransform frame = GameUi.Rect("UpdateFrame", _root);
            GameUi.Area(frame, 0.27f, 0.2f, 0.73f, 0.8f);
            _ui.Image(frame, Window);
            RectTransform header = GameUi.Rect("UpdateHeader", frame);
            GameUi.Area(header, 0f, 0.84f, 1f, 1f);
            _ui.Image(header, Header, false);
            _ui.Outline(frame, Accent, 3f);
            _panel = GameUi.Rect("UpdatePanel", frame);
            GameUi.Area(_panel, 0f, 0.02f, 1f, 1f);
        }

        _root.gameObject.SetActive(true);
        _shown = null;
        Build();
    }

    private void Hide()
    {
        if (_root)
        {
            _root.gameObject.SetActive(false);
        }
    }

    private void Build()
    {
        _shown = StateKey();
        GameUi.Clear(_panel);
        Label("NULLSERVERS UPDATE", 0.85f, 0.97f, 40);

        bool required = _outdated.Any(p => p.Required);
        string error;
        string progress;
        lock (_gate)
        {
            error = _error;
            progress = _progress;
        }

        if (_staged)
        {
            Label("The update is downloaded and checked.", 0.6f, 0.78f, 30);
            Label(error ?? "Restart the game to install it.", 0.45f, 0.6f);
            Button("Restart now", 0.07f, 0.2f, 0.93f, Restart);
            Button("Later", 0.07f, 0.07f, 0.93f, () => _dismissed = true);
            return;
        }

        if (_download is { IsCompleted: false })
        {
            Label("Downloading from the Nullframe relay...", 0.6f, 0.78f, 30);
            Label(progress, 0.45f, 0.6f);
            return;
        }

        string list = string.Join("\n", _outdated.Select(p => p.Name + " " + p.Version + (p.Required ? "  (required)" : "")));
        Label(list, 0.6f, 0.82f, 28);
        string notes = string.Join("\n", _outdated.Where(p => p.Notes.Length > 0).Select(p => p.Notes));
        Label(error != null ? "Download failed: " + error : notes, 0.36f, 0.6f, 22);
        if (required)
        {
            Label("This update is required to play on Nullframe servers.", 0.3f, 0.37f, 20);
        }

        Button(error != null ? "Try again" : "Update now", 0.07f, 0.17f, 0.93f, StartDownload);
        Button("Later", 0.07f, 0.06f, 0.93f, () => _dismissed = true);
    }

    private void Label(string text, float bottom, float top, int size = 26)
    {
        Text label = _ui.Label(_panel, text, size, TextAnchor.MiddleCenter);
        GameUi.Area(label.rectTransform, 0.07f, bottom, 0.93f, top);
    }

    private void Button(string title, float left, float bottom, float right, Action action)
    {
        Button button = _ui.Button(_panel, title, action);
        GameUi.Area(button.GetComponent<RectTransform>(), left, bottom, right, bottom + 0.09f);
    }
}
