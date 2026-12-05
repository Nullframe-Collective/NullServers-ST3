using NullRelay.Client;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal static class AccountMenu
{
    private static readonly Color Backdrop = new(0f, 0f, 0f, 0.82f);
    private static readonly Color Window = new(0.035f, 0.04f, 0.055f, 0.98f);
    private static readonly Color Header = new(0.16f, 0.045f, 0.055f, 1f);
    private static readonly Color Accent = new(0.75f, 0.25f, 0.28f, 1f);

    private static RectTransform _root;
    private static RectTransform _panel;
    private static GameUi _ui;
    private static Text _status;
    private static readonly List<Button> _actions = new();
    private static string _login = "";
    private static string _password = "";
    private static string _confirmation = "";
    private static string _recovery = "";
    private static string _mode = "login";
    private static string _error;
    private static bool _remember = true;
    private static bool _dirty;
    private static bool _manual;
    private static bool _bound;
    private static Button _back;
    private static string _shownStatus;
    private static bool _shownSigningIn;

    internal static bool Visible => _root && _root.gameObject.activeSelf;

    internal static bool CoversGameMenu => Visible || NullRelay.Client.ModeratorPanel.IsOpen;

    internal static void Update()
    {
        if (!_bound)
        {
            PlayerHandshake.Changed += () => _dirty = true;
            _bound = true;
        }

        if (!ServerMenu.AccountScreen)
        {
            if (Visible)
            {
                _root.gameObject.SetActive(false);
            }

            return;
        }

        if (PlayerHandshake.RecoveryCode.Length > 0)
        {
            if (!Visible)
            {
                Open(false);
            }
        }
        else if (Visible && PlayerHandshake.Verified && !_manual)
        {
            Close();
        }

        if (!Visible)
        {
            return;
        }

        bool rebuilt = _dirty;
        if (_dirty)
        {
            Build();
        }

        string status = _error ?? (PlayerHandshake.SigningIn ? "Connecting securely..." : PlayerHandshake.Error);
        if (_status && (rebuilt || status != _shownStatus))
        {
            _shownStatus = status;
            _status.text = status;
        }

        bool signingIn = PlayerHandshake.SigningIn;
        if (rebuilt || signingIn != _shownSigningIn)
        {
            _shownSigningIn = signingIn;
            foreach (Button button in _actions)
            {
                if (button)
                {
                    button.interactable = !signingIn || button == _back;
                }
            }
        }
    }

    internal static void Open(bool manual = true)
    {
        _manual = manual;
        if (_login.Length == 0)
        {
            _login = NullRelay.Client.Core.Identity.Login;
        }

        if (!_root)
        {
            Button template = AddonMenu.MenuTemplate(true);
            if (!template)
            {
                return;
            }

            GameObject target = new("NullFrameAccounts");
            _root = GameUi.Add<RectTransform>(target);
            Canvas canvas = GameUi.Add<Canvas>(target);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1200;
            CanvasScaler scaler = GameUi.Add<CanvasScaler>(target);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            GameUi.Add<GraphicRaycaster>(target);
            _ui = new GameUi(template, 1f);

            _ui.Image(_root, Backdrop);
            RectTransform frame = GameUi.Rect("AccountFrame", _root);
            GameUi.Area(frame, 0.29f, 0.11f, 0.71f, 0.89f);
            _ui.Image(frame, Window);

            RectTransform header = GameUi.Rect("AccountHeader", frame);
            GameUi.Area(header, 0f, 0.875f, 1f, 1f);
            _ui.Image(header, Header, false);
            RectTransform headerLine = GameUi.Rect("AccountHeaderLine", header);
            GameUi.Area(headerLine, 0f, 0f, 1f, 0f);
            headerLine.sizeDelta = new Vector2(0f, 2f);
            headerLine.pivot = new Vector2(0.5f, 0f);
            _ui.Image(headerLine, Accent, false);
            _ui.Outline(frame, Accent, 3f);

            _panel = GameUi.Rect("AccountPanel", frame);
            GameUi.Area(_panel, 0f, 0.015f, 1f, 1f);
        }

        _root.gameObject.SetActive(true);
        _dirty = true;
    }

    private static Text Label(string text, float bottom, float top, int size = 26)
    {
        Text label = _ui.Label(_panel, text, size, TextAnchor.MiddleCenter);
        GameUi.Area(label.rectTransform, 0.07f, bottom, 0.93f, top);
        return label;
    }

    private static InputField Field(
        string value,
        string hint,
        float bottom,
        Action<string> changed,
        bool secret = false)
    {
        InputField field = _ui.Input(_panel, value, hint, changed, secret ? 128 : 64);
        if (secret)
        {
            field.contentType = InputField.ContentType.Password;
        }

        GameUi.Area(field.GetComponent<RectTransform>(), 0.07f, bottom, 0.93f, bottom + 0.075f);
        return field;
    }

    private static Button Button(string title, float left, float bottom, float right, Action action)
    {
        Button button = _ui.Button(_panel, title, action);
        GameUi.Area(button.GetComponent<RectTransform>(), left, bottom, right, bottom + 0.075f);
        _actions.Add(button);
        if (title == "Back")
        {
            _back = button;
        }

        return button;
    }

    private static void Build()
    {
        _dirty = false;
        GameUi.Clear(_panel);

        _actions.Clear();
        _back = null;
        Label("NULLFRAME ACCOUNT", 0.87f, 0.97f, 40);
        if (PlayerHandshake.RecoveryCode.Length > 0)
        {
            Label("Account ready. Save your recovery code.", 0.72f, 0.85f, 30);
            Label("Keep this code private. It lets you reset your password without email.", 0.54f, 0.72f);
            InputField code = Field(PlayerHandshake.RecoveryCode, "", 0.42f, _ => { });
            code.readOnly = true;
            Button(
                "Copy recovery code",
                0.07f,
                0.29f,
                0.93f,
                () => GUIUtility.systemCopyBuffer = PlayerHandshake.RecoveryCode);
            Button("I saved it - Continue", 0.07f, 0.12f, 0.93f, () =>
            {
                PlayerHandshake.AcknowledgeRecovery();
                _password = _confirmation = _recovery = "";
                Close();
            });
            return;
        }

        if (PlayerHandshake.SignedIn)
        {
            Label("Signed in as " + PlayerHandshake.SignedInLogin, 0.69f, 0.84f, 32);
            Label(PlayerHandshake.Verified
                ? "Choose your nickname in the lobby or Customization."
                : "Saved on this PC. Nullframe rooms connect with this account.", 0.51f, 0.69f);
            Label("Account ID: " + NullRelay.Client.Core.Identity.AccountId, 0.38f, 0.49f, 22);
            Button("Sign out", 0.07f, 0.21f, 0.93f, () =>
            {
                PlayerHandshake.Logout();
                _manual = false;
                _dirty = true;
                ServerMenu.AccountSignedOut();
            });
            Button("Back", 0.07f, 0.08f, 0.93f, Close);
            return;
        }

        Button("Sign in", 0.07f, 0.76f, 0.34f, () => Mode("login"));
        Button("Register", 0.36f, 0.76f, 0.64f, () => Mode("register"));
        Button("Recover", 0.66f, 0.76f, 0.93f, () => Mode("recover"));
        Field(_login, "Login (A-Z, digits, . _ -)", 0.64f, value => _login = value);
        Field(_password, _mode == "recover" ? "New password (12+ characters)" : "Password (12+ characters)", 0.53f,
            value => _password = value, true);
        if (_mode == "register")
        {
            Field(_confirmation, "Confirm password", 0.42f, value => _confirmation = value, true);
        }
        else if (_mode == "recover")
        {
            Field(_recovery, "Recovery code", 0.42f, value => _recovery = value);
        }

        Button("Remember me: " + (_remember ? "ON" : "OFF"), 0.07f, 0.31f, 0.93f, () =>
        {
            _remember = !_remember;
            _dirty = true;
        });
        Button(_mode == "register"
            ? "Create account"
            : _mode == "recover" ? "Reset password" : "Sign in", 0.07f, 0.19f, 0.93f, Submit);
        _status = Label("", 0.07f, 0.18f, 22);
        Button("Back", 0.07f, 0.005f, 0.93f, () =>
        {
            Close();
            ServerMenu.CancelAccount();
        });
    }

    private static void Mode(string mode)
    {
        _mode = mode;
        _password = _confirmation = _recovery = "";
        _error = null;
        _dirty = true;
    }

    private static void Submit()
    {
        if (_login.Trim().Length is < 3 or > 32)
        {
            _error = "Login must contain 3 to 32 characters.";
            return;
        }

        if (_password.Length is < 12 or > 128)
        {
            _error = "Use a password of 12 to 128 characters.";
            return;
        }

        if (_mode == "register" && _password != _confirmation)
        {
            _error = "Passwords do not match.";
            return;
        }

        if (_mode == "recover" && _recovery.Trim().Length == 0)
        {
            _error = "Enter your recovery code.";
            return;
        }

        bool newPassword = _mode is "register" or "recover";
        if (newPassword && _password.Distinct().Count() < 6)
        {
            _error = "Use at least 6 different characters in your password.";
            return;
        }

        if (newPassword && _password.Contains(_login.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            _error = "Your password must not contain your login.";
            return;
        }

        _error = null;
        _manual = false;
        PlayerHandshake.Submit(_login, _password, _mode, _remember, _recovery);
        ServerMenu.AccountSubmitted();
    }

    private static void Close()
    {
        if (_root)
        {
            _root.gameObject.SetActive(false);
        }

        _password = _confirmation = _recovery = "";
        _manual = false;
    }
}
