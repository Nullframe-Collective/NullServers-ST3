using System.Globalization;
using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Network;
using NullServers.Room;
using NullServers.Server;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class ServerSettings
{
    private readonly ServerControl _control;
    private readonly PauseMenu _pause;
    private RoomMultiplayerMenu _menu;
    private GameUi _ui;
    private GameColorPicker _picker;
    private GameChoices _choices;
    private RectTransform _root;
    private RectTransform _content;
    private ScrollRect _scroll;
    private CanvasGroup _controls;
    private Text _status;
    private Text _preview;
    private Text _protection;
    private Slider _fogEnd;
    private float? _flightSpeed;
    private float? _voiceDistance;
    private float? _footstepDistance;
    private float _flightSpeedAt;
    private float _voiceDistanceAt;
    private float _footstepAt;
    private ChatOptions _chat;
    private float _chatAt;
    private string _roomId;
    private string _name;
    private string _capacity;
    private string _color;
    private string _scene;
    private string _mode;
    private string _minutes;
    private string _custards;
    private string _message;
    private string _state;
    private RenderOptions _render;
    private int _tab;
    private int _difficulty;
    private int _extra;
    private bool _muteGuests;
    private string[] _worldScale;
    private string[] _worldRotation;
    private string[] _worldGravity;
    private string[] _partPosition;
    private string[] _partScale;
    private string[] _partRotation;
    private MapPart _part;
    private float _row;
    private float _refreshAt;
    private readonly List<Button> _tabs = new();
    private readonly List<int> _tabPages = new();

    internal ServerSettings(ServerControl control, PauseMenu pause)
    {
        _control = control;
        _pause = pause;
        pause.Add("Server Settings", Open, () => _control.Access.CanOpen);
    }

    internal void Update()
    {
        if (!_root)
        {
            return;
        }

        RoomMultiplayerMenu menu = RoomMultiplayerMenu.Current;
        if (!_control.Access.CanOpen || !menu || menu != _menu || !menu.IsPaused || _control.Room.Id != _roomId)
        {
            Close();
            return;
        }

        _controls.interactable = !_control.Busy;
        if (_flightSpeed is { } speed && Time.unscaledTime >= _flightSpeedAt)
        {
            _flightSpeed = null;
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                FlightSpeed = speed
            }, out _message);
        }

        if (_voiceDistance is { } distance && Time.unscaledTime >= _voiceDistanceAt)
        {
            _voiceDistance = null;
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                VoiceDistance = distance
            }, out _message);
        }

        if (_footstepDistance is { } hearing && Time.unscaledTime >= _footstepAt)
        {
            _footstepDistance = null;
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                FootstepDistance = hearing
            }, out _message);
        }

        if (_chat != null && Time.unscaledTime >= _chatAt)
        {
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                Chat = _chat
            }, out _message);
            _chat = null;
        }

        _status.text = _message ?? _control.Access.Status ?? _control.Status ?? "Room management";
        _picker.Update();

        if (_preview)
        {
            bool valid = RoomName.TryParse(_name, out _, out var display, out var error);
            string color = RoomOptions.IsValidColor(_color) ? _color : "#FFFFFF";
            _preview.text = valid ? $"<color={color}>{display}</color>" : error;
        }

        if (_protection)
        {
            _protection.text = $"AntiCheat: ACTIVE · Blocked: {_control.Protection.Blocked} · Removed: {_control.Protection.Removed}";
        }

        if (Time.unscaledTime >= _refreshAt)
        {
            _refreshAt = Time.unscaledTime + 0.25f;
            if (State() != _state)
            {
                Page(false);
            }
        }
    }

    private void ReadRoomState()
    {
        Il2CppFishNet.Transporting.Relay.RelayRoomInfo room = _control.Room;
        _roomId = room.Id;
        _name = RoomName.ReadDisplay(room.RoomData, room.Name);
        _capacity = room.MaxPlayers.ToString();
        _color = RoomOptions.ReadNameColor(room.RoomData) ?? "#FFFFFF";

        RoomProperties properties = RoomProperties.Parse(room.RoomData);
        _scene = properties.MapName;
        _mode = properties.GameMode;
        _minutes = Math.Max(1, properties.RoundDuration / 60).ToString();
        _custards = properties.Custards.ToString();
        _difficulty = properties.Difficulty;
        _extra = properties.Extra;
        _muteGuests = properties.MuteGuests;

        _render = _control.Rendering.Current;
        if (!_control.Nullframe)
        {
            return;
        }

        WorldSettings world = _control.Access.Environment.World ?? WorldSettings.Default;
        _worldScale = VectorText(world.Scale);
        _worldRotation = VectorText(world.Rotation);
        _worldGravity = VectorText(world.Gravity);

        _part = _control.Rendering.Geometry.Aimed(Camera.main);
        _partPosition = _partScale = _partRotation = null;
    }

    private void Open()
    {
        if (!_control.Access.CanOpen || !_pause.Hide(this))
        {
            return;
        }

        _menu = _pause.Menu;
        _message = null;
        ReadRoomState();

        try
        {
            _ui = new GameUi(_pause.Settings);
            _root = GameUi.Rect("ServerSettings", _pause.Root);

            Text title = _ui.Label(_root, "Server Settings", 42);
            GameUi.Area(title.rectTransform, 0.32f, 0.82f, 0.92f, 0.91f);

            RectTransform navigation = GameUi.Rect("Sections", _root);
            GameUi.Area(navigation, 0.08f, 0.18f, 0.26f, 0.76f);

            _tabs.Clear();
            _tabPages.Clear();
            (string Name, int Page)[] tabs =
            [
                ("Room", 0), ("Round", 1), ("Players", 2), ("Bans", 3), ("Chat", 4), ("Rendering", 5), ("World", 6)
            ];
            if (!_control.Nullframe)
            {
                tabs = tabs[..^2];
            }

            if (_control.Access.StaffOnly)
            {
                tabs = tabs.Where(entry => entry.Page is 0 or 2 or 4).ToArray();
            }

            if (!tabs.Any(entry => entry.Page == _tab))
            {
                _tab = tabs[0].Page;
            }

            for (int index = 0; index < tabs.Length; index++)
            {
                int tab = tabs[index].Page;
                _tabPages.Add(tab);
                Button button = _ui.RowButton(_ui.Row(navigation, index * 64f, 54f), tabs[index].Name, () =>
                {
                    _tab = tab;
                    _message = null;
                    Page();
                });
                Text label = button.GetComponentInChildren(Il2CppType.Of<Text>(), true).Cast<Text>();
                GameUi.Fit(label, Mathf.RoundToInt(18f * _ui.Unit), Mathf.RoundToInt(42f * _ui.Unit));
                _tabs.Add(button);
            }

            Button back = _ui.Button(_root, "BACK", Close);
            GameUi.Area(back.GetComponent<RectTransform>(), 0.08f, 0.07f, 0.26f, 0.14f);
            _scroll = _ui.Scroll(_root, "ServerPages");
            GameUi.Area(_scroll.GetComponent<RectTransform>(), 0.32f, 0.17f, 0.92f, 0.79f);
            _content = _scroll.content;
            _controls = GameUi.Add<CanvasGroup>(_content.gameObject);
            _status = _ui.Label(_root, "", 23);
            _status.color = new Color(1f, 1f, 1f, 0.65f);
            GameUi.Area(_status.rectTransform, 0.32f, 0.055f, 0.92f, 0.14f);
            _picker = new GameColorPicker(_ui, _root);
            _choices = new GameChoices(_ui, _root);
            Page();
            _root.SetAsLastSibling();
        }
        catch
        {
            Close();
            throw;
        }
    }

    private void Close()
    {
        if (_control.Room?.Id == _roomId
            && _control.Access.CanOpen
            && (_flightSpeed.HasValue || _voiceDistance.HasValue || _footstepDistance.HasValue || _chat != null))
        {
            EnvironmentSettings settings = _control.Access.Environment;
            _control.Access.SetEnvironment(settings with
            {
                FlightSpeed = _flightSpeed ?? settings.FlightSpeed,
                VoiceDistance = _voiceDistance ?? settings.VoiceDistance,
                FootstepDistance = _footstepDistance ?? settings.FootstepDistance,
                Chat = _chat ?? settings.Chat
            }, out _message);
        }

        _flightSpeed = _voiceDistance = _footstepDistance = null;
        _chat = null;

        if (_root)
        {
            _root.gameObject.SetActive(false);
            Object.Destroy(_root.gameObject);
        }

        _root = null;
        _picker = null;
        _choices = null;
        _pause.Restore(this);
    }

    private string State()
    {
        return _tab switch
        {
            0 => _control.CanManage
                + ":"
                + _control.Room.IsVisible
                + ":"
                + RoomProperties.Parse(_control.Room.RoomData).IsOpen,
            2 => _control.CanManage + ":" + _control.Access.Environment.VoiceDistance + ":" + _control.Access.Environment.VoiceEcho + ":" + _control.Access.Environment.FootstepDistance + ":" + _control.Access.Environment.ShowPlayerLights + ":" + (_chat
                ?? _control.Access.Environment.Chat
                    ?? ChatOptions.Default).ShowAllNames + ":" + string.Join("|", _control.Access.Players.Select(player =>
                $"{player.Id}:{player.Account}:{player.Nickname}:{player.Guest}:{player.Trusted}:{player.Muted}:{_control.Access.CanGrant(player.Id)}")),
            3 or 4 => string.Join("|", (_tab == 4 ? _control.Access.MutedAccounts : _control.Access.Bans)
                .Select(entry => $"{entry.Account}:{entry.Nickname}:{entry.CreatedAt}")),
            5 => _render == null && _control.Rendering.Current != null ? "ready" : "",
            _ => ""
        };
    }

    private void Page(bool reset = true)
    {
        _choices.Close();
        _picker.Close();
        float position = reset ? 1f : _scroll.verticalNormalizedPosition;
        _scroll.StopMovement();
        GameUi.Clear(_content);
        _preview = _protection = null;
        _fogEnd = null;
        _row = 0f;
        _render ??= _control.Rendering.Current;

        switch (_tab)
        {
            case 0:
                Room();
                break;
            case 1:
                Round();
                break;
            case 2:
                Players();
                break;
            case 3:
                Accounts(false);
                break;
            case 4:
                Chat();
                break;
            case 5:
                Rendering();
                break;
            case 6:
                World();
                break;
        }

        _ui.Height(_content, Mathf.Max(0f, _row - 16f));
        Canvas.ForceUpdateCanvases();
        _scroll.verticalNormalizedPosition = position;

        for (int index = 0; index < _tabs.Count; index++)
        {
            GameUi.Select(_tabs[index], _tabPages[index] == _tab);
        }

        _state = State();
    }

    private RectTransform Line(float height = 52f)
    {
        RectTransform row = _ui.Row(_content, _row, height);
        _row += height + 16f;
        return row;
    }

    private Text Label(string text, int size = 26, float height = 52f) => _ui.Label(Line(height), text, size);

    private void Field(string title, string value, int limit, Action<string> changed)
    {
        RectTransform row = Line();
        _ui.Caption(row, title);
        _ui.Field(row, 0.46f, 1f, value, "", changed, limit);
    }

    private Button Action(string title, Action clicked, bool enabled = true, Color? color = null)
    {
        Button button = _ui.RowButton(Line(), title, clicked, color: color);
        button.interactable = enabled;
        return button;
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

    private void Room()
    {
        Label("Room Name", 28, 40f);
        _ui.Input(Line(), _name, "Room name", value => _name = value, RoomName.MaxDisplayBytes);

        if (_control.Nullframe)
        {
            _preview = Label("", 30, 60f);
            _preview.supportRichText = true;
            Text hint = Label("Partial color: <color=#FF5555>Red</color> White", 22, 36f);
            hint.supportRichText = true;
            Field("Max Players (up to 50)", _capacity, 2, value => _capacity = value);
            ColorField("Default Name Color", _color, value => _color = value);
        }

        Action(_control.Nullframe ? "Apply Room Settings" : "Rename Room", () =>
        {
            int capacity = _control.Room.MaxPlayers;
            if (_control.Nullframe && !int.TryParse(_capacity, out capacity))
            {
                _message = "Enter a valid player limit.";
                return;
            }

            _control.ApplyRoom(_name, capacity, _color, out _message);
        });

        Check("Private room (hidden from the lobby)", !_control.Room.IsVisible, value =>
            _control.SetRoomAccess(!value, null, out _message));
        Check("IsOpen (allow new players to join)", RoomProperties.Parse(_control.Room.RoomData).IsOpen, value =>
            _control.SetRoomAccess(null, value, out _message));
        Label("Private rooms can be joined by room code. Turning IsOpen off closes entry for new players.", 22, 70f);
        if (_control.Nullframe)
        {
            Check("Allow Guests (join without a Nullframe account)", RoomOptions.ReadGuests(_control.Room.RoomData), value =>
                _control.SetRoomAccess(null, null, out _message, value));
        }

        if (_control.CanManage && _control.Nullframe)
        {
            Action("Spawn Sandbox Console", () =>
                _message = _control.Tools.SpawnConsole(out var error)
                    ? "Sandbox console enabled. Use the game's console key to open it."
                    : error);
        }

        if (_control.CanManage)
        {
            _protection = Label("", 22, 64f);
        }

        if (_control.Nullframe && !_control.Access.StaffOnly)
        {
            Check("Keep ragdolls (up to 512)", _control.Access.Environment.KeepRagdolls, value =>
                _control.Access.SetEnvironment(_control.Access.Environment with
                {
                    KeepRagdolls = value
                }, out _message));
            Check("Sync ragdolls (off = like the original game)", _control.Access.Environment.SyncRagdolls, value =>
                _control.Access.SetEnvironment(_control.Access.Environment with
                {
                    SyncRagdolls = value
                }, out _message));
            Check("Throw Any One", _control.Access.Environment.ThrowAnyone, value =>
                _control.Access.SetEnvironment(_control.Access.Environment with
                {
                    ThrowAnyone = value
                }, out _message));
            Check("Allow flight for everyone (X)", _control.Access.Environment.AllowFlight, value =>
                _control.Access.SetEnvironment(_control.Access.Environment with
                {
                    AllowFlight = value
                }, out _message));
            Check("Flight passes through objects", _control.Access.Environment.FlightNoclip, value =>
                _control.Access.SetEnvironment(_control.Access.Environment with
                {
                    FlightNoclip = value
                }, out _message));
            Slider speed = Range("Flight speed", _control.Access.Environment.FlightSpeed, EnvironmentSettings.MinFlightSpeed, EnvironmentSettings.MaxFlightSpeed, value =>
            {
                _flightSpeed = Mathf.Round(value * 2f) / 2f;
                _flightSpeedAt = Time.unscaledTime + 0.4f;
            });
            speed.interactable = _control.Access.HostRights;
            Check("Allow prone for everyone (C)", _control.Access.Environment.AllowProne, value =>
                _control.Access.SetEnvironment(_control.Access.Environment with
                {
                    AllowProne = value
                }, out _message));
        }
    }

    private void Round()
    {
        Choice("Map", _scene ?? "Choose map", _control.Maps.Select(scene => (scene, scene)), value => _scene = value);
        Choice("Game Mode", _control.Modes.GetValueOrDefault(_mode ?? "") ?? _mode ?? "Choose mode",
            _control.Modes.Select(mode => (mode.Key, mode.Value)), value => _mode = value);
        Field("Timer (minutes, 1–60)", _minutes, 3, value => _minutes = value);
        Field("Custards (1–200)", _custards, 3, value => _custards = value);
        string[] difficulty = ["Easy", "Normal", "Hard", "Impossible"];
        Choice("Difficulty", difficulty[Math.Clamp(_difficulty, 0, 3)],
            difficulty.Select((name, index) => (index.ToString(), name)), value => _difficulty = int.Parse(value));
        string[] extras = ["NONE", "SHRINK", "BIG HEADS", "PAPERTUBBIES"];
        Choice("Extras", extras[Math.Clamp(_extra, 0, extras.Length - 1)],
            extras.Select((name, index) => (index.ToString(), name)), value => _extra = int.Parse(value));
        Action("Mute Guests: " + (_muteGuests ? "ON" : "OFF"), () =>
        {
            _muteGuests = !_muteGuests;
            Page(false);
        });
        Label("Starts a fresh round for everyone. Scores, teams and map objects reset.", 23, 72f);
        Action("Start New Round", () =>
        {
            if (!int.TryParse(_minutes, out var minutes) || !int.TryParse(_custards, out var custards))
            {
                _message = "Enter valid round settings.";
                return;
            }

            _control.RestartRound(_scene, _mode, minutes, custards, _difficulty, _muteGuests, _extra, out _message);
            if (_message == null)
            {
                Close();
            }
        });
    }

    private Slider Range(string title, float value, float minimum, float maximum, Action<float> changed) =>
        _ui.Range(Line(), title, value, minimum, maximum, changed);

    private void Rendering()
    {
        if (_render == null)
        {
            Label("Wait for the map to initialize.");
            return;
        }

        Check("Hide map clouds", _render.HideClouds, value => _render = _render with { HideClouds = value });
        Action("Fog: " + (_render.Fog ? "ON" : "OFF"), () =>
        {
            _render = _render with
            {
                Fog = !_render.Fog
            };
            Page(false);
        });
        Choice("Fog mode", ((FogMode)_render.FogMode).ToString(),
            Enumerable.Range(1, 3).Select(mode => (mode.ToString(), ((FogMode)mode).ToString())),
            value => _render = _render with { FogMode = int.Parse(value) });
        ColorField("Fog color", _render.FogColor, value => _render = _render with { FogColor = value });
        Choice("Fog color animation", new[] { "Static", "RGB", "Gradient cycle" }[_render.FogAnimation],
            Enumerable.Range(
                0,
                3).Select(index => (index.ToString(), new[] { "Static", "RGB", "Gradient cycle" }[index])),
            value => _render = _render with { FogAnimation = int.Parse(value) });
        ColorField("Fog second color", _render.FogColor2, value => _render = _render with { FogColor2 = value });
        Range("Fog color speed", _render.FogSpeed, 0f, 1f, value => _render = _render with { FogSpeed = value });
        Range("Fog density", _render.FogDensity, 0f, 0.1f, value => _render = _render with { FogDensity = value });
        Range("Fog start", _render.FogStart, 0f, 2000f, value =>
        {
            _render = _render with
            {
                FogStart = value
            };
            if (_fogEnd)
            {
                _fogEnd.minValue = value;
            }
        });
        _fogEnd = Range(
            "Fog end",
            _render.FogEnd,
            _render.FogStart,
            5000f,
            value => _render = _render with { FogEnd = value });

        var skyboxes = _control.Rendering.Skyboxes.Keys.OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => (name, name)).Prepend(("", "OFF"));
        Choice("Skybox", _render.Skybox ? _render.SkyboxName : "OFF", skyboxes, value =>
            _render = _render with
            {
                Skybox = value.Length > 0,
                SkyboxName = value.Length > 0 ? value : _render.SkyboxName
            });
        Field("Skybox image URL", _render.SkyboxUrl ?? "", Customization.Appearance.UrlLimit,
            value => _render = _render with
            {
                SkyboxUrl = value.Trim(),
                Skybox = value.Trim().Length > 0
                || _render.Skybox
            });
        Label(
            "Direct PNG/JPEG (8 MB) or GIF (16 MB), up to 2048 pixels per side. Heavy GIFs are resized automatically. A 2:1 image wraps around the sky; clear the URL to restore the built-in skybox.",
            22,
            105f);
        if (_control.Rendering.ImageError != null)
        {
            Label(_control.Rendering.ImageError, 22, 70f);
        }

        Check(
            "Repeat image on every skybox face",
            _render.TileSkyImage,
            value => _render = _render with { TileSkyImage = value });
        Choice("Sky appearance", new[] { "Material / image", "Solid color", "RGB", "Vertical gradient" }[_render.SkyMode],
            Enumerable.Range(
                0,
                4).Select(index => (index.ToString(), new[] { "Material / image", "Solid color", "RGB", "Vertical gradient" }[index])),
            value => _render = _render with { SkyMode = int.Parse(value) });
        ColorField("Sky top / solid color", _render.SkyColor, value => _render = _render with { SkyColor = value });
        ColorField("Sky bottom color", _render.SkyColor2, value => _render = _render with { SkyColor2 = value });
        Range("Sky RGB speed", _render.SkySpeed, 0f, 1f, value => _render = _render with { SkySpeed = value });
        Range("Skybox exposure", _render.Exposure, 0f, 5f, value => _render = _render with { Exposure = value });

        ColorField("Ambient color", _render.AmbientColor, value => _render = _render with { AmbientColor = value });
        Choice("Ambient color animation", new[] { "Static", "RGB", "Gradient cycle" }[_render.AmbientAnimation],
            Enumerable.Range(
                0,
                3).Select(index => (index.ToString(), new[] { "Static", "RGB", "Gradient cycle" }[index])),
            value => _render = _render with { AmbientAnimation = int.Parse(value) });
        ColorField(
            "Ambient second color",
            _render.AmbientColor2,
            value => _render = _render with { AmbientColor2 = value });
        Range(
            "Ambient color speed",
            _render.AmbientSpeed,
            0f,
            1f,
            value => _render = _render with { AmbientSpeed = value });
        Range(
            "Ambient light",
            _render.AmbientIntensity,
            0f,
            5f,
            value => _render = _render with { AmbientIntensity = value });
        Range(
            "Reflections",
            _render.ReflectionIntensity,
            0f,
            2f,
            value => _render = _render with { ReflectionIntensity = value });
        Range("Sun light", _render.SunIntensity, 0f, 5f, value => _render = _render with { SunIntensity = value });

        Label("Applies to all players in this room. Original map settings return when you leave.", 23, 72f);
        Action("Apply Rendering", () =>
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                Rendering = _render
            }, out _message));
        Action("Restore Map Defaults", () =>
        {
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                Rendering = null
            }, out _message);
            _render = _control.Rendering.Original;
            Page(false);
        });
    }

    private void Check(string title, bool value, Action<bool> changed)
    {
        RectTransform row = Line();
        _ui.Label(row, title, 26);
        RectTransform box = GameUi.Rect("Check", row);
        box.anchorMin = box.anchorMax = new Vector2(1f, 0.5f);
        box.pivot = new Vector2(1f, 0.5f);
        box.sizeDelta = Vector2.one * (40f * _ui.Unit);
        box.anchoredPosition = new Vector2(-10f * _ui.Unit, 0f);
        Image background = _ui.Image(box, Color.white);
        Toggle toggle = GameUi.Add<Toggle>(box.gameObject);
        ColorBlock colors = toggle.colors;
        colors.normalColor = colors.selectedColor = new Color(0f, 0f, 0f, 0.28f);
        colors.highlightedColor = new Color(0f, 0f, 0f, 0.48f);
        colors.pressedColor = new Color(0f, 0f, 0f, 0.65f);
        colors.disabledColor = new Color(0f, 0f, 0f, 0.12f);
        colors.fadeDuration = 0.1f;
        toggle.colors = colors;
        _ui.Frame(toggle);
        RectTransform check = GameUi.Rect("Mark", box);
        GameUi.Area(check, 0.24f, 0.24f, 0.76f, 0.76f);
        toggle.targetGraphic = background;
        toggle.graphic = _ui.Image(check, new Color(1f, 1f, 1f, 0.9f), false);
        toggle.SetIsOnWithoutNotify(value);
        toggle.interactable = _control.Access.HostRights;
        toggle.onValueChanged.AddListener(DelegateSupport.ConvertDelegate<UnityAction<bool>>(changed));
    }

    private static string[] VectorText(Point3 point) => new[] { point.X, point.Y, point.Z }.Select(value => value.ToString(
        "0.###",
        CultureInfo.InvariantCulture)).ToArray();

    private static bool ParseVector(string[] values, out Point3 point)
    {
        point = null;
        if (values is not { Length: 3 })
        {
            return false;
        }

        float[] parsed = new float[3];
        for (int index = 0; index < 3; index++)
        {
            if (!float.TryParse(
                values[index].Replace(',', '.'),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out parsed[index])
                || !float.IsFinite(parsed[index]))
            {
                return false;
            }
        }

        point = new Point3(parsed[0], parsed[1], parsed[2]);
        return true;
    }

    private void VectorFields(string title, string[] values)
    {
        for (int index = 0; index < 3; index++)
        {
            int axis = index;
            Field(title + " " + "XYZ"[index], values[index], 16, value => values[axis] = value);
        }
    }

    private void World()
    {
        Label("Map transform and gravity", 30);
        VectorFields("Map scale", _worldScale);
        VectorFields("Map rotation", _worldRotation);
        VectorFields("Gravity", _worldGravity);
        Label(
            "Scale: 0.1–10 per axis. Gravity affects props, ragdolls and players. Changes apply to everyone and reset when the room closes.",
            22,
            85f);
        Label(
            "NPC navigation follows the original map: this game build has no runtime navigation builder. Large geometry changes can affect AI routes.",
            22,
            85f);
        Action("Apply World Settings", () =>
        {
            if (!ParseVector(_worldScale, out var scale)
                || !ParseVector(_worldRotation, out var rotation)
                || !ParseVector(_worldGravity, out var gravity))
            {
                _message = "Enter finite X, Y and Z values.";
                return;
            }

            WorldSettings world = new(scale, rotation, gravity, _control.Access.Environment.World?.Parts);
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                World = world
            }, out _message);
        });
        Action("Restore World Defaults", () =>
        {
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                World = null
            }, out _message);
            _worldScale = VectorText(WorldSettings.Default.Scale);
            _worldRotation = VectorText(WorldSettings.Default.Rotation);
            _worldGravity = VectorText(WorldSettings.Default.Gravity);
            Page(false);
        });

        Label("Aimed map part: " + _control.Rendering.Geometry.Name(_part), 27, 75f);
        Label(
            "Aim at a static map object before opening Server Settings. Networked characters, UI and scripted network objects are excluded.",
            22,
            75f);
        if (_part == null)
        {
            return;
        }

        _partPosition ??= VectorText(_part.Position);
        _partScale ??= VectorText(_part.Scale);
        _partRotation ??= VectorText(Sandbox.SandboxWorld.Point(Sandbox.SandboxWorld.Quaternion(_part.Rotation).eulerAngles));
        VectorFields("Part position", _partPosition);
        VectorFields("Part size", _partScale);
        VectorFields("Part rotation", _partRotation);
        ColorField("Part color", _part.Color, value => _part = _part with { Color = value });
        Action("Visible: " + (_part.Visible ? "ON" : "OFF"), () =>
        {
            _part = _part with { Visible = !_part.Visible };
            Page(false);
        });
        Action("Collisions: " + (_part.Solid ? "ON" : "OFF"), () =>
        {
            _part = _part with { Solid = !_part.Solid };
            Page(false);
        });
        Action("Apply Map Part", () =>
        {
            if (!ParseVector(_partPosition, out var position)
                || !ParseVector(_partScale, out var size)
                || !ParseVector(_partRotation, out var angles))
            {
                _message = "Enter finite values for the map part.";
                return;
            }

            MapPart changed = _part with
            {
                Position = position,
                Scale = size,
                Rotation = Sandbox.SandboxWorld.Rotation(Quaternion.Euler(angles.X, angles.Y, angles.Z))
            };
            WorldSettings world = _control.Access.Environment.World ?? WorldSettings.Default;
            MapPart[] parts = (world.Parts ?? Array.Empty<MapPart>()).Where(part => part.Path != changed.Path)
                .Append(changed)
                .ToArray();
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                World = world with
                {
                    Parts = parts
                }
            }, out _message);

            if (_message == null)
            {
                _part = changed;
            }
        });
        Action("Restore Map Part", () =>
        {
            WorldSettings world = _control.Access.Environment.World ?? WorldSettings.Default;
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                World = world with
                {
                    Parts = world.Parts?.Where(part => part.Path != _part.Path).ToArray()
                }
            }, out _message);
        });
    }

    private void Players()
    {
        if (_control.Nullframe)
        {
            ChatOptions options = _chat ?? _control.Access.Environment.Chat ?? ChatOptions.Default;
            Check("Show all nicknames", options.ShowAllNames, value =>
            {
                ChatOptions changed = (_chat ?? _control.Access.Environment.Chat ?? ChatOptions.Default) with
                {
                    ShowAllNames = value
                };
                if (_control.Access.SetEnvironment(_control.Access.Environment with
                {
                    Chat = changed
                }, out _message))
                {
                    _chat = null;
                }
            });
        }

        Slider distance = Range("Voice distance (m)", _voiceDistance ?? _control.Access.Environment.VoiceDistance,
            EnvironmentSettings.MinVoiceDistance, EnvironmentSettings.MaxVoiceDistance, value =>
            {
                _voiceDistance = Mathf.Round(value);
                _voiceDistanceAt = Time.unscaledTime + 0.4f;
            });
        distance.interactable = _control.Access.HostRights;
        Label("VoiceChat: maximum hearing distance for everyone in this room.", 22, 54f);
        Check("Voice echo for everyone", _control.Access.Environment.VoiceEcho, value =>
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                VoiceEcho = value
            }, out _message));

        Slider footsteps = Range("Player footsteps distance (m, 0 = off)", _footstepDistance
            ?? _control.Access.Environment.FootstepDistance, 0f, 60f, value =>
        {
            _footstepDistance = Mathf.Round(value);
            _footstepAt = Time.unscaledTime + 0.4f;
        });
        footsteps.interactable = _control.Access.HostRights;
        Check("Show other players' flashlights", _control.Access.Environment.ShowPlayerLights, value =>
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                ShowPlayerLights = value
            }, out _message));

        if (_control.Access.Players.Count == 0)
        {
            Label("No players connected.");
        }

        foreach (RoomPlayer player in _control.Access.Players)
        {
            RectTransform row = Line(160f);
            Text name = _ui.Label(row, player.Nickname + (player.Id == 0
                ? " (Host)"
                : player.Trusted ? " (Admin)" : ""), 30);
            GameUi.Area(name.rectTransform, 0f, 0.62f, 0.6f, 1f);
            Text account = _ui.Label(row, $"Account: {player.Account} · ID: {player.Id}" + (player.Guest
                ? " · Guest"
                : ""), 22);
            GameUi.Area(account.rectTransform, 0f, 0.32f, 0.6f, 0.62f);
            if (player.Id == 0)
            {
                continue;
            }

            Button kick = _ui.Button(row, "KICK", () => _control.Kick(player.Id, player.Account, false, out _message));
            GameUi.Area(kick.GetComponent<RectTransform>(), 0.64f, 0.62f, 0.8f, 1f);
            Button ban = _ui.Button(row, "BAN", () => _control.Kick(player.Id, player.Account, true, out _message));
            GameUi.Area(ban.GetComponent<RectTransform>(), 0.82f, 0.62f, 1f, 1f);
            ban.interactable = !player.Guest || _control.UsesRelayModeration(true);

            bool immune = NullServers.Players.RoleTags.IsRoomImmune(player.Id);
            kick.interactable = !immune;
            ban.interactable &= !immune;
            Button mute = _ui.Button(row, player.Muted ? "UNMUTE CHAT" : "MUTE CHAT",
                () => _control.Access.SetMuted(player.Id, player.Account, !player.Muted, out _message));
            GameUi.Area(mute.GetComponent<RectTransform>(), 0.64f, 0.22f, 1f, 0.6f);
            if (_control.CanManage && (player.Trusted || _control.Access.CanGrant(player.Id)))
            {
                Button trusted = _ui.Button(row, player.Trusted
                    ? "Revoke Server Settings Access"
                    : "Grant Server Settings Access",
                    () => _control.Access.SetTrusted(player.Id, player.Account, !player.Trusted, out _message));
                GameUi.Area(trusted.GetComponent<RectTransform>(), 0f, 0f, 0.6f, 0.3f);
            }
        }
    }

    private void Chat()
    {
        ChatOptions chat = _control.Access.Environment.Chat ?? ChatOptions.Default;

        void Change(Func<ChatOptions, ChatOptions> change)
        {
            _chat = change(_chat ?? _control.Access.Environment.Chat ?? ChatOptions.Default);
            _chatAt = Time.unscaledTime + 0.4f;
        }

        Label("Chat", 28, 40f);
        Action("Open chat log", () =>
        {
            Close();
            ChatLogMenu.Current?.Open();
        });
        if (_control.Access.StaffOnly)
        {
            return;
        }

        Action("Restore original chat", () =>
        {
            ChatOptions restored = ChatOptions.Default with
            {
                NativeStyle = true,
                ShowAllNames = (_chat ?? chat).ShowAllNames
            };
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                Chat = restored
            }, out _message);
            _chat = null;
            Page(false);
        });
        Action("Reset chat settings", () =>
        {
            ChatOptions restored = ChatOptions.Default with
            {
                ShowAllNames = (_chat ?? chat).ShowAllNames
            };
            _control.Access.SetEnvironment(_control.Access.Environment with
            {
                Chat = restored
            }, out _message);
            _chat = null;
            Page(false);
        });
        Check(
            "Original game chat layout",
            chat.NativeStyle,
            value => Change(options => options with { NativeStyle = value }));
        Check(
            "Allow <color>, <b>, <i>, <size> in messages",
            chat.AllowRichText,
            value => Change(options => options with { AllowRichText = value }));
        Check(
            "Show images from chat links",
            chat.ShowImages,
            value => Change(options => options with { ShowImages = value }));
        ColorField("Message color", chat.TextColor, value => Change(options => options with { TextColor = value }));
        Check("Bold messages", chat.Bold, value => Change(options => options with { Bold = value }));
        Check("Italic messages", chat.Italic, value => Change(options => options with { Italic = value }));
        Range(
            "Message lifetime, seconds (0 = keep)",
            chat.Lifetime,
            0f,
            120f,
            value => Change(options => options with { Lifetime = Mathf.Round(value) }));
        Range(
            "Visible lines",
            chat.Lines,
            1f,
            20f,
            value => Change(options => options with { Lines = Mathf.RoundToInt(value) }));
        Range(
            "Chat width",
            chat.Width,
            0.2f,
            0.9f,
            value => Change(options => options with { Width = Mathf.Round(value * 100f) / 100f }));
        Range(
            "Text size",
            chat.TextSize,
            0.6f,
            2f,
            value => Change(options => options with { TextSize = Mathf.Round(value * 10f) / 10f }));
        Range(
            "Background",
            chat.Background,
            0f,
            1f,
            value => Change(options => options with { Background = Mathf.Round(value * 100f) / 100f }));
        Check("Role-play commands", chat.RolePlay, value => Change(options => options with { RolePlay = value }));
        Label("Role-play: /me action · /do description · /try action (random success) · /roll [max] · /b or // out of character. " +
            "While typing, the mouse wheel and PageUp/PageDown scroll the chat history.", 21, 90f);
        Label("Muted accounts", 28, 40f);
        Accounts(true);
    }

    private void Accounts(bool muted)
    {
        Label(muted ? _control.Access.Mutes.LoadError ??
            "Chat mutes use account names and remain until removed. Nickname changes do not remove a mute." :
            _control.Bans.LoadError
                ?? "Bans use authenticated accounts and survive nickname changes. Guest accounts cannot be banned persistently.", 23, 90f);
        IReadOnlyList<BanEntry> entries = muted ? _control.Access.MutedAccounts : _control.Access.Bans;
        if (entries.Count == 0)
        {
            Label(muted ? "No muted accounts." : "No banned accounts.");
        }

        foreach (BanEntry entry in entries.ToArray())
        {
            RectTransform row = Line(110f);
            Text name = _ui.Label(row, muted ? entry.Nickname : entry.Account, 28);
            GameUi.Area(name.rectTransform, 0f, 0.5f, 0.7f, 1f);
            Text detail = _ui.Label(row, muted
                ? entry.Account
                : entry.Nickname + " · " + entry.CreatedAt.ToLocalTime().ToString("g"), 22);
            GameUi.Area(detail.rectTransform, 0f, 0f, 0.7f, 0.5f);
            Button remove = _ui.Button(row, muted ? "UNMUTE" : "UNBAN", () =>
            {
                if (muted)
                {
                    _control.Access.SetMuted(-1, entry.Account, false, out _message);
                }
                else
                {
                    _control.Unban(entry.Account, out _message);
                }
            });
            GameUi.Area(remove.GetComponent<RectTransform>(), 0.76f, 0.5f, 1f, 1f);
        }
    }
}
