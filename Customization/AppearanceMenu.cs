using Il2Cpp;
using Il2CppCodeStage.AntiCheat.Storage;
using Il2CppInterop.Runtime;
using NullServers.Additional;
using NullServers.Players;
using NullServers.Room;
using NullServers.UI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.Customization;

internal sealed class AppearanceMenu
{
    private const int FlashlightTab = 2;
    private readonly PauseMenu _pause;
    private readonly LiveAppearance _appearance;
    private readonly PlayerProfiles _profiles;
    private ModelPreview _preview;
    private SyncCustomization _source;
    private RoomMultiplayerMenu _menu;
    private GameUi _ui;
    private GameColorPicker _picker;
    private GameChoices _choices;
    private RectTransform _root;
    private RectTransform _model;
    private ScrollRect _scroll;
    private Canvas _canvas;
    private Text _name;
    private Text _status;
    private Text _rotate;
    private Slider _zoom;
    private readonly List<Button> _tabs = new();
    private Appearance _draft;
    private Appearance _shown;
    private FlashlightSettings _flashlight;
    private string _nickname;
    private string _nameColor;
    private string _gradientColor;
    private string _chatColor;
    private string _message;
    private readonly List<string> _extraColors = new();
    private NameColorMode _colorMode;
    private bool _reverse;
    private bool _relayRenamePending;
    private float _colorSpeed;
    private float _previewAt;
    private float _row;
    private float _lighting = 0.8f;
    private int _tab;
    private bool _dragging;
    private Vector2 _mouse;

    internal AppearanceMenu(PauseMenu pause, LiveAppearance appearance, PlayerProfiles profiles)
    {
        _pause = pause;
        _appearance = appearance;
        _profiles = profiles;
        pause.Add("Customization", Open, () => pause.Available);
    }

    private void Open()
    {
        if (!_appearance.Local || !_pause.Hide(this))
        {
            return;
        }

        try
        {
            _source = _appearance.Local;
            _menu = _pause.Menu;
            LoadDraft();

            _message = null;
            _dragging = false;
            _mouse = Input.mousePosition;
            _previewAt = 0f;
            _preview = new ModelPreview(_source, _appearance);
            _ui = new GameUi(_pause.Settings);
            _root = GameUi.Rect("AppearanceMenu", _pause.Root);
            _canvas = _root.GetComponentInParent(Il2CppType.Of<Canvas>()).Cast<Canvas>();
            _picker = new GameColorPicker(_ui, _root);
            _choices = new GameChoices(_ui, _root);

            BuildTabs();
            BuildPreview();

            _scroll = _ui.Scroll(_root, "AppearancePages");
            GameUi.Area(_scroll.GetComponent<RectTransform>(), 0.48f, 0.23f, 0.93f, 0.73f);
            Button apply = _ui.Button(_root, "Apply Changes", Apply);
            GameUi.Area(apply.GetComponent<RectTransform>(), 0.48f, 0.14f, 0.93f, 0.2f);
            _status = _ui.Label(_root, "", 23);
            GameUi.Area(_status.rectTransform, 0.48f, 0.035f, 0.93f, 0.125f);
            Page();
            _root.SetAsLastSibling();
        }
        catch
        {
            Close();
            throw;
        }
    }

    private void LoadDraft()
    {
        _draft = LiveAppearance.Read(_source);
        if (!_draft.UseSkin)
        {
            _draft = _draft with
            {
                HeadUrl = ObscuredPrefs.GetString("HeadURL"),
                BodyUrl = ObscuredPrefs.GetString("BodyURL"),
                ArmsUrl = ObscuredPrefs.GetString("ArmsURL"),
                LegsUrl = ObscuredPrefs.GetString("LegsURL")
            };
        }

        _shown = _draft;
        _flashlight = ClientPreferences.Flashlight;
        _relayRenamePending = false;
        _nickname = !_profiles.CanRename
            || string.IsNullOrWhiteSpace(_profiles.Local.Nickname) ? _profiles.DefaultName : _profiles.Local.Nickname;
        _nameColor = _profiles.Local.ColorHex;
        _gradientColor = _profiles.Local.GradientColor;
        _colorMode = _profiles.Local.ColorMode;
        _colorSpeed = _profiles.Local.ColorSpeed;
        _reverse = _profiles.Local.Reverse;
        _chatColor = _profiles.Local.ChatColor;
        _extraColors.Clear();
        _extraColors.AddRange(_profiles.Local.ExtraColors ?? Array.Empty<string>());
    }

    private PlayerProfile Draft() => PlayerProfile.Normalize(
        string.IsNullOrWhiteSpace(_nickname) ? _profiles.DefaultName : _nickname,
        _nameColor, _colorMode, _gradientColor, _colorSpeed, _extraColors.ToArray(), _reverse, _chatColor);

    private void BuildTabs()
    {
        Text title = _ui.Label(_root, "Customization", 42);
        GameUi.Area(title.rectTransform, 0.48f, 0.82f, 0.93f, 0.91f);
        _tabs.Clear();
        string[] tabs = ["Profile", "Skin", "Flashlight"];
        float width = 0.45f / tabs.Length;

        for (int index = 0; index < tabs.Length; index++)
        {
            int tab = index;
            Button button = _ui.Button(_root, tabs[index], () =>
            {
                _tab = tab;
                _message = null;
                Page();
            });
            GameUi.Area(
                button.GetComponent<RectTransform>(),
                0.48f + index * width,
                0.75f,
                0.47f + (index + 1) * width,
                0.81f);
            _tabs.Add(button);
        }
    }

    private void BuildPreview()
    {
        _name = _ui.Label(_root, "", 32, TextAnchor.MiddleCenter);
        _name.supportRichText = true;
        GameUi.Fit(_name, Mathf.RoundToInt(24f * _ui.Unit), Mathf.RoundToInt(40f * _ui.Unit));
        GameUi.Area(_name.rectTransform, 0.08f, 0.79f, 0.43f, 0.85f);
        RectTransform health = GameUi.Rect("PreviewHealth", _root);
        GameUi.Area(health, 0.14f, 0.78f, 0.37f, 0.786f);
        _ui.Image(health, new Color(0.1f, 0.92f, 0.15f), false);

        _model = GameUi.Rect("ModelPreview", _root);
        GameUi.Area(_model, 0.08f, 0.34f, 0.43f, 0.77f);
        _ui.Image(_model, new Color(1f, 1f, 1f, 0.005f));
        RectTransform image = GameUi.Rect("ModelImage", _model);
        RawImage model = GameUi.Add<RawImage>(image.gameObject);
        model.texture = _preview.Texture;
        model.raycastTarget = false;
        AspectRatioFitter aspect = GameUi.Add<AspectRatioFitter>(image.gameObject);
        aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspect.aspectRatio = (float)_preview.Texture.width / _preview.Texture.height;
        Text hint = _ui.Label(_root, "Drag to rotate · Scroll to zoom", 22, TextAnchor.MiddleCenter);
        GameUi.Area(hint.rectTransform, 0.08f, 0.305f, 0.43f, 0.34f);

        RectTransform zoom = GameUi.Rect("PreviewZoom", _root);
        GameUi.Area(zoom, 0.08f, 0.24f, 0.43f, 0.295f);
        _zoom = _ui.Range(zoom, "Zoom", _preview.Zoom, 0.7f, 2.5f, value => _preview.Zoom = value);
        RectTransform light = GameUi.Rect("PreviewLight", _root);
        GameUi.Area(light, 0.08f, 0.18f, 0.43f, 0.235f);
        _ui.Range(light, "Preview Light", _lighting, 0.15f, 2f, value => _lighting = value);
        Button rotate = _ui.Button(_root, "", () => _preview.AutoRotate = !_preview.AutoRotate);
        GameUi.Area(rotate.GetComponent<RectTransform>(), 0.08f, 0.11f, 0.43f, 0.17f);
        _rotate = rotate.GetComponentInChildren(Il2CppType.Of<Text>(), true).Cast<Text>();
        Button back = _ui.Button(_root, "BACK", Close);
        GameUi.Area(back.GetComponent<RectTransform>(), 0.08f, 0.035f, 0.26f, 0.095f);
    }

    private void Close()
    {
        if (_root)
        {
            _root.gameObject.SetActive(false);
            Object.Destroy(_root.gameObject);
        }

        _root = null;
        _preview?.Dispose();
        _preview = null;
        _picker = null;
        _choices = null;
        _pause.Restore(this);
    }

    internal void Update()
    {
        if (_preview == null)
        {
            return;
        }

        if (!_root
            || !_pause.Available
            || !_source
            || _appearance.Local != _source
            || !_menu
            || _menu != _pause.Menu
            || !_menu.IsPaused)
        {
            Close();
            return;
        }

        if (_relayRenamePending && NullRelay.Client.PlayerHandshake.PendingNickname == null)
        {
            _relayRenamePending = false;
            _nickname = _profiles.Local.Nickname;
            _message = NullRelay.Client.PlayerHandshake.Error.Length > 0
                ? NullRelay.Client.PlayerHandshake.Error : "Nickname confirmed by the relay.";
            Page(false);
        }

        _picker.Update();
        if (Time.unscaledTime >= _previewAt)
        {
            _shown = _draft;
        }

        _preview.Lighting = _lighting;
        _preview.Update(_shown, _appearance.Textures);
        _name.text = Draft().RichName;
        _rotate.text = "Auto Rotate: " + (_preview.AutoRotate ? "ON" : "OFF");
        _status.text = _tab == FlashlightTab
            ? _message ?? "Apply Changes updates your flashlight."
            : (_draft.UseSkin ? _appearance.Textures.ErrorFor(_draft.Urls) : null) ?? _message ??
                "Apply updates your character without respawning.";

        Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
        Vector2 mouse = Input.mousePosition;
        bool inside = RectTransformUtility.RectangleContainsScreenPoint(_model, mouse, camera);

        if (_picker.IsOpen || _choices.IsOpen)
        {
            _dragging = false;
        }
        else
        {
            if (inside && Input.GetMouseButtonDown(0))
            {
                _dragging = true;
            }

            if (_dragging && Input.GetMouseButton(0))
            {
                Vector2 delta = mouse - _mouse;
                if (delta.sqrMagnitude > 0f)
                {
                    _preview.Rotate(new Vector2(delta.x, -delta.y));
                }
            }

            if (inside && Input.mouseScrollDelta.y != 0f)
            {
                _zoom.value = Mathf.Clamp(_preview.Zoom + Input.mouseScrollDelta.y * 0.08f, 0.7f, 2.5f);
            }

            if (Input.GetMouseButtonUp(0))
            {
                _dragging = false;
            }
        }

        _mouse = mouse;
    }

    private RectTransform Line(float height = 58f)
    {
        RectTransform row = _ui.Row(_scroll.content, _row, height);
        _row += height + 16f;
        return row;
    }

    private void Page(bool reset = true)
    {
        _picker.Close();
        _choices.Close();
        float position = reset ? 1f : _scroll.verticalNormalizedPosition;
        _scroll.StopMovement();
        GameUi.Clear(_scroll.content);
        _row = 0f;

        switch (_tab)
        {
            case 0:
                Profile();
                break;
            case 1:
                Skin();
                break;
            case FlashlightTab:
                Flashlight();
                break;
        }

        _ui.Height(_scroll.content, Mathf.Max(0f, _row - 16f));
        Canvas.ForceUpdateCanvases();
        _scroll.verticalNormalizedPosition = position;

        for (int index = 0; index < _tabs.Count; index++)
        {
            GameUi.Select(_tabs[index], index == _tab);
        }
    }

    private void ColorField(string title, string value, Action<string> changed)
    {
        RectTransform row = Line();
        _ui.Caption(row, title);
        _ui.ColorField(row, value, _picker, changed);
    }

    private void Choice(
        string title,
        string value,
        IEnumerable<(string Key, string Title)> choices,
        Action<string> selected)
    {
        RectTransform row = Line();
        _ui.Caption(row, title);
        _ui.RowButton(row, value + "  [v]", () => _choices.Open(title, choices, key =>
        {
            selected(key);
            Page(false);
        }), 0.46f);
    }

    private void Profile()
    {
        _ui.Label(Line(40f), "Nickname", 28);
        InputField nickname = _ui.Input(
            Line(),
            _nickname,
            "Nickname",
            value => _nickname = value,
            PlayerProfile.NameLimit * 2);
        nickname.readOnly = !_profiles.CanRename;
        ColorField("Nickname Color", _nameColor, value => _nameColor = value);
        Choice("Color Mode", ModeTitle(_colorMode), Enum.GetValues<NameColorMode>().Select(mode => (mode.ToString(), ModeTitle(mode))),
            value => _colorMode = Enum.Parse<NameColorMode>(value));

        if (_colorMode == NameColorMode.Gradient)
        {
            ColorField("Color 2", _gradientColor, value => _gradientColor = value);
            for (int index = 0; index < _extraColors.Count; index++)
            {
                int color = index;
                ColorField("Color " + (index + 3), _extraColors[index], value => _extraColors[color] = value);
            }

            RectTransform colors = Line();
            if (_extraColors.Count < PlayerProfile.ExtraColorLimit)
            {
                _ui.RowButton(colors, "+ Add Color", () =>
                {
                    _extraColors.Add(_extraColors.Count > 0 ? _extraColors[^1] : _gradientColor);
                    Page(false);
                }, 0f, 0.49f);
            }

            if (_extraColors.Count > 0)
            {
                _ui.RowButton(colors, "- Remove Color", () =>
                {
                    _extraColors.RemoveAt(_extraColors.Count - 1);
                    Page(false);
                }, 0.51f, 1f);
            }
        }
        else if (_colorMode == NameColorMode.Blink)
        {
            ColorField("Blink Color", _gradientColor, value => _gradientColor = value);
        }

        if (_colorMode != NameColorMode.Static)
        {
            _ui.Range(Line(), "Color Speed", _colorSpeed, 0.1f, 5f, value => _colorSpeed = value);
            _ui.RowButton(Line(), "Reverse Direction: " + (_reverse ? "ON" : "OFF"), () =>
            {
                _reverse = !_reverse;
                Page(false);
            });
        }

        _ui.Label(Line(40f), "Chat", 28);
        ColorField("Chat Text Color", _chatColor, value => _chatColor = value);
    }

    private static string ModeTitle(NameColorMode mode) => mode switch
    {
        NameColorMode.Rgb => "RGB",
        NameColorMode.Gradient => "Gradient",
        NameColorMode.Pulse => "Pulse (dark to bright)",
        NameColorMode.Blink => "Blink",
        NameColorMode.Rainbow => "Rainbow Letters",
        NameColorMode.Shine => "Shine",
        _ => "Static"
    };

    private void Skin()
    {
        string HatName(int id) => id < 0
            ? "None"
            : _appearance.Hats.TryGetValue(id, out var title) ? title : _source.Hats[id].name;

        for (int slot = 0; slot < (_appearance.SlotsAvailable ? 4 : 1); slot++)
        {
            int selectedSlot = slot;
            int[] hats = new[] { _draft.Hat }.Concat(_draft.ExtraHats ?? [-1, -1, -1]).ToArray();
            IEnumerable<int> choices = Enumerable.Range(0, Math.Min(256, _source.Hats.Count))
                .Where(id => id == 0 ? selectedSlot == 0 : !hats.Where((
                    _,
                    index) => index != selectedSlot).Contains(id));
            if (slot > 0)
            {
                choices = choices.Prepend(-1);
            }

            Choice(_appearance.SlotsAvailable ? "Hat Slot " + (slot + 1) : "Hat", HatName(hats[slot]),
                choices.Select(id => (id.ToString(), HatName(id))), value =>
                {
                    int[] selection = new[] { _draft.Hat }.Concat(_draft.ExtraHats ?? [-1, -1, -1]).ToArray();
                    selection[selectedSlot] = int.Parse(value);
                    _draft = _draft with
                    {
                        Hat = selection[0],
                        ExtraHats = _appearance.SlotsAvailable ? selection[1..] : null
                    };
                    _previewAt = 0f;
                });
        }

        ColorField("Fur Color", _draft.FurColor, value =>
        {
            _draft = _draft with
            {
                FurColor = value
            };
            _previewAt = 0f;
        });
        _ui.RowButton(Line(), "Custom Skin: " + (_draft.UseSkin ? "ON" : "OFF"), () =>
        {
            _draft = _draft with
            {
                UseSkin = !_draft.UseSkin
            };
            _previewAt = 0f;
            Page(false);
        });
        UrlField("Head URL", _draft.HeadUrl, value => _draft = _draft with { HeadUrl = value });
        UrlField("Body URL", _draft.BodyUrl, value => _draft = _draft with { BodyUrl = value });
        UrlField("Arms URL", _draft.ArmsUrl, value => _draft = _draft with { ArmsUrl = value });
        UrlField("Legs URL", _draft.LegsUrl, value => _draft = _draft with { LegsUrl = value });
    }

    private void Flashlight()
    {
        _ui.RowButton(Line(), "Custom Flashlight: " + (_flashlight.Enabled ? "ON" : "OFF"), () =>
        {
            _flashlight = _flashlight with
            {
                Enabled = !_flashlight.Enabled
            };
            _message = null;
            Page(false);
        });
        ColorField("Beam Color", _flashlight.Color, value => _flashlight = _flashlight with { Color = value });
        _ui.Range(Line(), "Brightness", _flashlight.Intensity, FlashlightSettings.MinIntensity, FlashlightSettings.MaxIntensity,
            value => _flashlight = _flashlight with { Intensity = value });
        _ui.Range(Line(), "Range (m)", _flashlight.Range, FlashlightSettings.MinRange, FlashlightSettings.MaxRange,
            value => _flashlight = _flashlight with { Range = value });
        _ui.RowButton(Line(), "Restore Defaults", () =>
        {
            _flashlight = new();
            _message = null;
            Page(false);
        });
    }

    private void UrlField(string title, string value, Action<string> changed)
    {
        _ui.Label(Line(40f), title, 28);
        _ui.Input(Line(), value, "https://...", url =>
        {
            changed(url);
            _previewAt = Time.unscaledTime + 0.5f;
        }, Appearance.UrlLimit);
    }

    private void Apply()
    {
        if (_tab == FlashlightTab)
        {
            if (_flashlight.Enabled && !RoomOptions.IsValidColor(_flashlight.Color))
            {
                _message = "Enter a beam color in #RRGGBB format.";
                return;
            }

            ClientPreferences.SaveFlashlight(_flashlight);
            _flashlight = ClientPreferences.Flashlight;
            _message = _flashlight.Enabled ? "Custom flashlight settings saved." : "Default flashlight settings saved.";
            Page(false);
            return;
        }

        string[] urls = _draft.Urls.Select(url => url.Trim()).ToArray();
        _draft = _draft with
        {
            HeadUrl = urls[0],
            BodyUrl = urls[1],
            ArmsUrl = urls[2],
            LegsUrl = urls[3]
        };
        if (_appearance.Apply(_draft, out var error))
        {
            PlayerProfile profile = Draft();
            _profiles.Save(_profiles.CanRename
                ? profile.Nickname
                : _profiles.Local.Nickname, profile.ColorHex, profile.ColorMode, profile.GradientColor, profile.ColorSpeed,
                profile.ExtraColors ?? Array.Empty<string>(), profile.Reverse, profile.ChatColor);
            _relayRenamePending = NullRelay.Client.PlayerHandshake.PendingNickname != null;
            _nickname = _profiles.CanRename
                ? NullRelay.Client.PlayerHandshake.PendingNickname ?? _profiles.Local.Nickname : _profiles.DefaultName;
            _message = _relayRenamePending
                ? "Confirming nickname with the relay..."
                : "Appearance and profile colors applied.";
            Page(false);
        }
        else
        {
            _message = error;
        }
    }
}
