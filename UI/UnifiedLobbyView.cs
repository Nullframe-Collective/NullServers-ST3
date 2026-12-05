using Il2CppInterop.Runtime;
using NullServers.Network;
using NullServers.Players;
using NullServers.Room;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class UnifiedLobbyView
{
    private readonly RelaySession _session;
    private readonly PlayerProfiles _profiles;
    private readonly Action<LobbyRoom> _join;
    private readonly Action<string> _lookup;
    private readonly Action<LobbyGroup> _host;
    private readonly Action _refresh;
    private readonly Action _back;
    private readonly Dictionary<LobbyGroup, Texture2D> _logos = new();
    private readonly Dictionary<LobbyGroup, RoomSection> _sections = new();
    private readonly Dictionary<string, RoomRow> _rows = new(StringComparer.OrdinalIgnoreCase);
    private GameUi _ui;
    private RectTransform _root;
    private RectTransform _content;
    private RectTransform _profile;
    private RectTransform _style;
    private Text _stylePreview;
    private GameChoices _choices;
    private ScrollRect _scroll;
    private RectTransform _viewport;
    private RectTransform _hint;
    private Text _hintText;
    private CanvasGroup _controls;
    private Text _status;
    private Text _officialCount;
    private Text _nullframeCount;
    private Text _refreshLabel;
    private Text _accountLabel;
    private InputField _nickname;
    private InputField _code;
    private GameColorPicker _picker;
    private string _search = "";
    private string _message;
    private string _accountName;
    private int _revision = -1;
    private bool _dirty = true;
    private bool _profileDirty = true;
    private LobbyGroup _profileGroup;

    internal string InitialNickname => _profiles.Local.Nickname;
    internal bool Visible => _root && _root.gameObject.activeInHierarchy;
    internal string RefreshCaption { get; set; } = "Refresh";

    internal LobbyGroup ProfileGroup
    {
        get => _profileGroup;
        set
        {
            if (_profileGroup == value)
            {
                return;
            }

            CommitName();
            _profileGroup = value;
            _profileDirty = true;
        }
    }

    internal UnifiedLobbyView(RelaySession session, PlayerProfiles profiles, Action<LobbyRoom> join,
        Action<LobbyGroup> host, Action<string> lookup, Action refresh, Action back)
    {
        _session = session;
        _profiles = profiles;
        _join = join;
        _lookup = lookup;
        _host = host;
        _refresh = refresh;
        _back = back;
        profiles.LocalChanged += _ => _profileDirty = true;
        NullRelay.Client.PlayerHandshake.Changed += () =>
        {
            _profileDirty = true;
            _accountName = NullRelay.Client.PlayerHandshake.Nickname;
        };
    }

    private Text Text(Transform parent, string value, int size = 22, TextAnchor alignment = TextAnchor.MiddleLeft) =>
        _ui.Label(parent, value, size, alignment);

    private Button Button(Transform parent, string value, Action action, bool accent = false)
    {
        Button button = _ui.Button(parent, value, action);
        if (accent)
        {
            GameUi.Select(button, true);
        }

        return button;
    }

    private InputField Field(
        Transform parent,
        string value,
        string hint,
        Action<string> changed = null,
        int limit = 80) =>
        _ui.Input(parent, value, hint, changed, limit);

    private void Create()
    {
        GameObject canvasObject = new("NullFrameUnifiedLobby");
        canvasObject.layer = 5;
        _root = GameUi.Add<RectTransform>(canvasObject);
        Canvas canvas = GameUi.Add<Canvas>(canvasObject);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        CanvasScaler scaler = GameUi.Add<CanvasScaler>(canvasObject);
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        GameUi.Add<GraphicRaycaster>(canvasObject);
        Button template = AddonMenu.MenuTemplate(true);
        _ui = new GameUi(template, 1f);
        _controls = GameUi.Add<CanvasGroup>(canvasObject);
        _ui.Image(_root, Color.clear);
        RectTransform panel = GameUi.Rect("LobbyPanel", _root);
        GameUi.Area(panel, 0.035f, 0.035f, 0.965f, 0.965f);
        _ui.Image(panel, new Color(0f, 0f, 0f, 0.65f));
        Text title = Text(panel, "LOBBY", 42);
        GameUi.Area(title.rectTransform, 0.025f, 0.905f, 0.32f, 0.98f);
        Text caption = Text(panel, "Find a room or host your own game.", 24);
        caption.color = new Color(0.63f, 0.68f, 0.76f);
        GameUi.Area(caption.rectTransform, 0.025f, 0.865f, 0.68f, 0.92f);
        Button account = Button(panel, "Nullframe Account", () => AccountMenu.Open());
        _accountLabel = account.GetComponentInChildren<Text>();
        GameUi.Fit(_accountLabel, 14, _accountLabel.fontSize);
        GameUi.Area(account.GetComponent<RectTransform>(), 0.36f, 0.925f, 0.54f, 0.975f);

        _officialCount = Text(panel, "ZeoWorks Players: —", 26, TextAnchor.MiddleRight);
        GameUi.Area(_officialCount.rectTransform, 0.55f, 0.925f, 0.97f, 0.975f);
        _nullframeCount = Text(panel, "Nullframe Players: —", 26, TextAnchor.MiddleRight);
        GameUi.Area(_nullframeCount.rectTransform, 0.55f, 0.88f, 0.97f, 0.93f);
        InputField search = Field(panel, _search, "Search room name, code, map or mode...", value =>
        {
            _search = value;
            _dirty = true;
        });
        GameUi.Area(search.GetComponent<RectTransform>(), 0.025f, 0.8f, 0.82f, 0.855f);
        Button refresh = Button(panel, "Refresh", _refresh);
        _refreshLabel = refresh.GetComponentInChildren<Text>();
        GameUi.Area(refresh.GetComponent<RectTransform>(), 0.835f, 0.8f, 0.975f, 0.855f);
        _scroll = _ui.Scroll(panel, "CombinedRooms");
        GameUi.Area(_scroll.GetComponent<RectTransform>(), 0.025f, 0.25f, 0.975f, 0.78f);
        _content = _scroll.content;
        _viewport = _scroll.viewport ? _scroll.viewport : _scroll.GetComponent<RectTransform>();
        _rows.Clear();
        _sections.Clear();
        _profile = GameUi.Rect("LobbyProfile", panel);
        GameUi.Area(_profile, 0.025f, 0.135f, 0.975f, 0.24f);
        Text codeTitle = Text(panel, "Room name / code", 24);
        GameUi.Area(codeTitle.rectTransform, 0.025f, 0.075f, 0.18f, 0.125f);
        _code = Field(panel, "", "Enter a room code", limit: 80);
        GameUi.Area(_code.GetComponent<RectTransform>(), 0.185f, 0.075f, 0.7f, 0.125f);
        Button join = Button(panel, "Join", JoinCode);
        GameUi.Area(join.GetComponent<RectTransform>(), 0.715f, 0.075f, 0.82f, 0.125f);
        Button host = Button(panel, "Host Game", () =>
        {
            CommitName();
            _host(NullRelay.Client.PlayerHandshake.CanSignIn || _session.Directory.Error(LobbyGroup.ZeoWorks) != null
                ? LobbyGroup.Nullframe
                : LobbyGroup.ZeoWorks);
        }, true);
        GameUi.Area(host.GetComponent<RectTransform>(), 0.835f, 0.075f, 0.975f, 0.125f);
        Button back = Button(panel, "Back", _back);
        GameUi.Area(back.GetComponent<RectTransform>(), 0.025f, 0.015f, 0.15f, 0.06f);
        CanvasGroup navigation = GameUi.Add<CanvasGroup>(back.gameObject);
        navigation.ignoreParentGroups = true;
        _status = Text(panel, "", 22, TextAnchor.MiddleRight);
        _status.color = new Color(0.66f, 0.71f, 0.79f);
        GameUi.Area(_status.rectTransform, 0.17f, 0.015f, 0.975f, 0.06f);
        _picker = new GameColorPicker(_ui, _root);
        _choices = new GameChoices(_ui, _root);
        _hint = GameUi.Rect("HostHint", _root);
        _hint.anchorMin = _hint.anchorMax = _root.pivot;
        _hint.pivot = new Vector2(0f, 1f);
        _ui.Image(_hint, new Color(0.02f, 0.025f, 0.04f, 0.94f), false);
        _hintText = Text(_hint, "", 22);
        _hintText.horizontalOverflow = HorizontalWrapMode.Overflow;
        _hintText.verticalOverflow = VerticalWrapMode.Overflow;
        _hintText.rectTransform.offsetMin = new Vector2(14f, 0f);
        _hintText.rectTransform.offsetMax = new Vector2(-14f, 0f);
        _hint.gameObject.SetActive(false);
        _dirty = _profileDirty = true;
    }

    internal void Show(string status, bool busy)
    {
        if (!_root)
        {
            Create();
        }

        _root.gameObject.SetActive(true);
        _controls.interactable = !busy;
        _picker.Update();

        string accountName = _profiles.AccountName;
        if (!string.IsNullOrWhiteSpace(accountName))
        {
            _accountName = accountName;
        }

        if (ProfileGroup == LobbyGroup.ZeoWorks && _nickname && _nickname.readOnly &&
            _nickname.text != (_accountName ?? ""))
        {
            _nickname.SetTextWithoutNotify(_accountName ?? "");
        }

        if (_stylePreview)
        {
            _stylePreview.text = PreviewProfile().RichName;
        }

        _status.text = NullRelay.Client.PlayerHandshake.Error.Length > 0 ? NullRelay.Client.PlayerHandshake.Error :
            NullRelay.Client.PlayerHandshake.PendingNickname != null
                ? "Confirming nickname with the relay..."
                : _message ?? status;
        _refreshLabel.text = RefreshCaption;
        string login = NullRelay.Client.PlayerHandshake.SignedInLogin;
        _accountLabel.text = login.Length > 0 ? "Nullframe: " + login : "Nullframe Account";

        _officialCount.text = "ZeoWorks Players: " + (_session.Directory.IsReady(LobbyGroup.ZeoWorks)
            ? _session.Directory.Players(LobbyGroup.ZeoWorks).ToString()
            : "—");
        _nullframeCount.text = "Nullframe Players: " + (_session.Directory.IsReady(LobbyGroup.Nullframe)
            ? _session.Directory.Players(LobbyGroup.Nullframe).ToString()
            : "—");

        if (_revision != _session.Directory.Revision || _dirty)
        {
            _revision = _session.Directory.Revision;
            RebuildRooms();
        }

        if (_profileDirty && (!_nickname || !_nickname.isFocused))
        {
            RebuildProfile();
        }

        UpdateHint();
    }

    private void UpdateHint()
    {
        Vector2 mouse = Input.mousePosition;
        RoomRow hovered = null;
        if (_controls.interactable && !_style && !_picker.IsOpen && !_choices.IsOpen &&
            RectTransformUtility.RectangleContainsScreenPoint(_viewport, mouse, null))
        {
            foreach (RoomRow row in _rows.Values)
            {
                if (row.Rect && row.Rect.gameObject.activeInHierarchy &&
                    RectTransformUtility.RectangleContainsScreenPoint(row.Rect, mouse, null))
                {
                    hovered = row;
                    break;
                }
            }
        }

        string host = hovered?.Room.Host;
        if (host == null)
        {
            if (_hint.gameObject.activeSelf)
            {
                _hint.gameObject.SetActive(false);
            }

            return;
        }

        string caption = "Host: " + host;
        if (_hintText.text != caption)
        {
            _hintText.text = caption;
        }

        Vector2 size = new(_hintText.preferredWidth + 28f, _hintText.preferredHeight + 14f);
        _hint.sizeDelta = size;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, mouse, null, out Vector2 local);
        Rect bounds = _root.rect;
        local += new Vector2(20f, -20f);
        local.x = Mathf.Min(local.x, bounds.xMax - size.x);
        local.y = Mathf.Max(local.y, bounds.yMin + size.y);
        _hint.anchoredPosition = local;
        _hint.SetAsLastSibling();
        if (!_hint.gameObject.activeSelf)
        {
            _hint.gameObject.SetActive(true);
        }
    }

    internal void ClearMessage() => _message = null;

    internal void Hide()
    {
        if (_root)
        {
            _root.gameObject.SetActive(false);
        }

        if (_hint)
        {
            _hint.gameObject.SetActive(false);
        }
    }

    private Texture2D Logo(LobbyGroup group)
    {
        if (_logos.TryGetValue(group, out var texture) && texture)
        {
            return texture;
        }

        string file = group == LobbyGroup.Nullframe ? "Nullframe" : "ZeoWorks";
        using Stream stream = typeof(UnifiedLobbyView).Assembly.GetManifestResourceStream("NullServers.Lobby."
            + file
            + ".png");
        if (stream == null)
        {
            return null;
        }

        using MemoryStream data = new();
        stream.CopyTo(data);
        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(texture, data.ToArray(), true))
        {
            Object.Destroy(texture);
            return null;
        }

        _logos[group] = texture;
        return texture;
    }

    private void RebuildRooms()
    {
        _dirty = false;
        float position = _scroll.verticalNormalizedPosition;
        HashSet<string> visible = new(StringComparer.OrdinalIgnoreCase);
        float y = 0f;

        foreach (LobbyGroup group in new[] { LobbyGroup.Nullframe, LobbyGroup.ZeoWorks })
        {
            if (!_sections.TryGetValue(group, out var section))
            {
                _sections[group] = section = CreateSection(group);
            }

            _ui.SetRow(section.Header, y, 82f);
            int count = _session.Directory.Group(group).Count();
            section.Count.text = count + (count == 1 ? " room" : " rooms");
            y += 92f;
            var rooms = _session.Directory.Group(group, _search).ToArray();

            section.Empty.gameObject.SetActive(rooms.Length == 0);
            section.Columns.gameObject.SetActive(rooms.Length > 0);
            if (rooms.Length == 0)
            {
                _ui.SetRow(section.Empty, y, 72f);
                section.Message.text = _session.Directory.Error(group) ??
                    (!_session.Directory.IsReady(group) ? "Loading rooms..." :
                    count == 0 ? "No rooms in the lobby yet..." : "No rooms match your search.");
                y += 86f;
                continue;
            }

            _ui.SetRow(section.Columns, y, 30f);
            y += 37f;

            foreach (LobbyRoom room in rooms)
            {
                visible.Add(room.Id);
                if (!_rows.TryGetValue(room.Id, out var row))
                {
                    _rows[room.Id] = row = CreateRoomRow(room);
                }

                _ui.SetRow(row.Rect, y, 74f);
                UpdateRoomRow(row, room);
                y += 82f;
            }

            y += 20f;
        }

        foreach (string id in _rows.Keys.Where(id => !visible.Contains(id)).ToArray())
        {
            _rows[id].Rect.gameObject.SetActive(false);
            Object.Destroy(_rows[id].Rect.gameObject);
            _rows.Remove(id);
        }

        _ui.Height(_content, y);
        Canvas.ForceUpdateCanvases();
        _scroll.verticalNormalizedPosition = position;
    }

    private sealed record RoomSection(
        RectTransform Header,
        Text Count,
        RectTransform Empty,
        Text Message,
        RectTransform Columns);

    private RoomSection CreateSection(LobbyGroup group)
    {
        RectTransform header = _ui.Row(_content, 0f, 82f);
        _ui.Image(header, new Color(1f, 1f, 1f, 0.035f));
        Texture2D logo = Logo(group);

        if (logo)
        {
            RectTransform image = GameUi.Rect("CommunityLogo", header);
            GameUi.Area(image, 0.015f, 0.08f, 0.24f, 0.92f);
            RawImage graphic = GameUi.Add<RawImage>(image.gameObject);
            graphic.texture = logo;
            graphic.raycastTarget = false;
            AspectRatioFitter ratio = GameUi.Add<AspectRatioFitter>(image.gameObject);
            ratio.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            ratio.aspectRatio = (float)logo.width / logo.height;
        }
        else
        {
            Text title = Text(header, group == LobbyGroup.Nullframe ? "NULLFRAME" : "ZEOWORKS OFFICIAL", 25);
            GameUi.Area(title.rectTransform, 0.02f, 0f, 0.45f, 1f);
        }

        Text count = Text(header, "", 24, TextAnchor.MiddleRight);
        count.color = new Color(0.65f, 0.7f, 0.78f);
        GameUi.Area(count.rectTransform, 0.6f, 0f, 0.98f, 1f);
        RectTransform empty = _ui.Row(_content, 0f, 72f);
        Text message = Text(empty, "", 22, TextAnchor.MiddleCenter);
        message.color = new Color(0.58f, 0.63f, 0.72f);
        RectTransform columns = _ui.Row(_content, 0f, 30f);
        Columns(columns);
        return new RoomSection(header, count, empty, message, columns);
    }

    private void Columns(RectTransform parent)
    {
        foreach (var column in new[] { ("ROOM NAME", 0.015f, 0.4f), ("MODE", 0.41f, 0.57f), ("PLAYERS", 0.58f, 0.68f), ("MAP", 0.69f, 0.88f) })
        {
            Text text = Text(parent, column.Item1, 20);
            text.color = new Color(0.5f, 0.57f, 0.68f);
            GameUi.Area(text.rectTransform, column.Item2, 0f, column.Item3, 1f);
        }
    }

    private sealed class RoomRow
    {
        internal LobbyRoom Room;
        internal RectTransform Rect;
        internal Text Name;
        internal Text Mode;
        internal Text Players;
        internal Text Map;
        internal Text JoinCaption;
        internal Button Join;
    }

    private RoomRow CreateRoomRow(LobbyRoom room)
    {
        RoomRow row = new()
        {
            Room = room,
            Rect = _ui.Row(_content, 0f, 74f)
        };
        Button select = Button(row.Rect, "", () =>
        {
            ProfileGroup = row.Room.Group;
            _message = null;
        });
        select.targetGraphic.CrossFadeColor(select.colors.normalColor, 0f, true, true);
        row.Name = Text(select.transform, "", 28);
        GameUi.Area(row.Name.rectTransform, 0.015f, 0.1f, 0.4f, 0.9f);
        row.Mode = Text(select.transform, "", 25);
        GameUi.Area(row.Mode.rectTransform, 0.41f, 0.1f, 0.57f, 0.9f);
        row.Players = Text(select.transform, "", 28);
        GameUi.Area(row.Players.rectTransform, 0.58f, 0.1f, 0.68f, 0.9f);
        row.Map = Text(select.transform, "", 25);
        GameUi.Area(row.Map.rectTransform, 0.69f, 0.1f, 0.87f, 0.9f);
        row.Join = Button(select.transform, "", () =>
        {
            ProfileGroup = row.Room.Group;
            CommitName();
            _message = null;
            _join(row.Room);
        }, room.Group == LobbyGroup.Nullframe);
        GameUi.Area(row.Join.GetComponent<RectTransform>(), 0.885f, 0.17f, 0.985f, 0.83f);
        row.JoinCaption = row.Join.GetComponentInChildren<Text>();
        row.Join.interactable = room.Joinable;
        row.Join.targetGraphic.CrossFadeColor(room.Joinable
            ? row.Join.colors.normalColor
            : row.Join.colors.disabledColor, 0f, true, true);
        return row;
    }

    private static void UpdateRoomRow(RoomRow row, LobbyRoom room)
    {
        if (row.Room.Group != room.Group)
        {
            GameUi.Select(row.Join, room.Group == LobbyGroup.Nullframe);
        }

        row.Room = room;
        string name = room.DisplayName;
        Color color = Color.white;
        bool styled = room.Group == LobbyGroup.Nullframe && RoomName.TryParse(name, out _, out name, out _);
        if (!styled)
        {
            name = room.DisplayName;
        }

        if (styled && ColorUtility.TryParseHtmlString(RoomOptions.ReadNameColor(room.Data), out var tint))
        {
            color = tint;
        }

        row.Name.text = name;
        row.Name.color = color;
        row.Name.supportRichText = styled;
        row.Mode.text = room.Mode;
        row.Players.text = room.Players + " / " + room.Capacity;
        row.Map.text = room.Map;
        row.JoinCaption.text = !room.Open ? "Closed" : room.Players >= room.Capacity ? "Full" : "Join";
        row.Join.interactable = room.Joinable;
    }

    private void CommitName()
    {
        if (_nickname
            && !_nickname.readOnly
            && ProfileGroup == LobbyGroup.Nullframe
            && _nickname.text != _profiles.Local.Nickname)
        {
            NullRelay.Client.PlayerHandshake.DesiredNickname = _nickname.text;
            _profiles.Save(_nickname.text, _profiles.Local.ColorHex);
        }
    }

    private void RebuildProfile()
    {
        _profileDirty = false;
        GameUi.Clear(_profile);
        Text title = Text(_profile, "NICKNAME PREVIEW", 20);
        title.color = new Color(0.56f, 0.63f, 0.74f);
        GameUi.Area(title.rectTransform, 0f, 0.68f, 0.32f, 1f);

        foreach (LobbyGroup context in new[] { LobbyGroup.Nullframe, LobbyGroup.ZeoWorks })
        {
            bool nullframe = context == LobbyGroup.Nullframe;
            Button tab = Button(_profile, nullframe
                ? "Nullframe name"
                : "ZeoWorks name", () => ProfileGroup = context);
            GameUi.Area(tab.GetComponent<RectTransform>(), nullframe
                ? 0.57f
                : 0.79f, 0.69f, nullframe ? 0.78f : 1f, 1f);
            GameUi.Select(tab, ProfileGroup == context);
        }

        _nickname = Field(_profile, ProfileGroup == LobbyGroup.Nullframe
            ? _profiles.Local.Nickname
            : _accountName ?? "",
            ProfileGroup == LobbyGroup.Nullframe ? _accountName ?? "Nickname" : "Waiting for account...");
        _nickname.readOnly = ProfileGroup == LobbyGroup.ZeoWorks;
        _nickname.onEndEdit.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction<string>>(
            new Action<string>(_ => CommitName())));
        GameUi.Area(_nickname.GetComponent<RectTransform>(), 0f, 0.08f, 0.65f, 0.62f);
        Button effect = Button(_profile, "Style: " + _profiles.Local.ColorMode, () =>
        {
            CommitName();
            OpenStyle();
        });
        GameUi.Area(effect.GetComponent<RectTransform>(), 0.665f, 0.08f, 0.85f, 0.62f);
        Button color = Button(_profile, "Color", () =>
        {
            CommitName();
            _picker.Open(_profiles.Local.ColorHex, value => _profiles.Save(_profiles.Local.Nickname, value));
        });
        GameUi.Area(color.GetComponent<RectTransform>(), 0.865f, 0.08f, 1f, 0.62f);
        Image swatch = _ui.Image(GameUi.Rect("NameColor", color.transform), Color.white, false);
        ColorUtility.TryParseHtmlString(_profiles.Local.ColorHex, out Color tint);
        swatch.color = tint;
        GameUi.Area(swatch.rectTransform, 0.08f, 0.3f, 0.2f, 0.7f);
    }

    private PlayerProfile PreviewProfile()
    {
        string name = ProfileGroup == LobbyGroup.Nullframe ? _profiles.Local.Nickname : _accountName;
        return _profiles.Local.With(string.IsNullOrWhiteSpace(name) ? _accountName ?? "Nickname" : name);
    }

    private void OpenStyle()
    {
        _picker.Close();
        _choices.Close();

        if (_style)
        {
            Object.Destroy(_style.gameObject);
        }

        _style = GameUi.Rect("NicknameStyle", _root);
        _ui.Image(_style, new Color(0f, 0f, 0f, 0.8f));
        RectTransform panel = GameUi.Rect("StylePanel", _style);
        GameUi.Area(panel, 0.25f, 0.1f, 0.75f, 0.9f);
        _ui.Image(panel, new Color(0.025f, 0.03f, 0.045f, 0.98f));
        Text title = Text(panel, "Nickname style", 32, TextAnchor.MiddleCenter);
        GameUi.Area(title.rectTransform, 0.04f, 0.88f, 0.96f, 0.98f);
        _stylePreview = Text(panel, "", 28, TextAnchor.MiddleCenter);
        _stylePreview.supportRichText = true;
        GameUi.Area(_stylePreview.rectTransform, 0.04f, 0.79f, 0.96f, 0.88f);
        ScrollRect scroll = _ui.Scroll(panel, "StyleOptions");
        GameUi.Area(scroll.GetComponent<RectTransform>(), 0.05f, 0.14f, 0.95f, 0.77f);
        float y = 0f;

        RectTransform Line()
        {
            RectTransform row = _ui.Row(scroll.content, y, 60f);
            y += 78f;
            return row;
        }

        PlayerProfile profile = _profiles.Local;
        RectTransform mode = Line();
        _ui.Caption(mode, "Effect");
        _ui.RowButton(mode, profile.ColorMode + "  [v]", () => _choices.Open("Nickname effect",
            Enum.GetValues<NameColorMode>().Select(value => (value.ToString(), value.ToString())), value =>
            {
                _profiles.Save(_profiles.Local.Nickname, _profiles.Local.ColorHex, Enum.Parse<NameColorMode>(value));
                OpenStyle();
            }), 0.46f);

        void Color(string title, string value, Action<string> changed)
        {
            RectTransform row = Line();
            _ui.Caption(row, title);
            _ui.ColorField(row, value, _picker, changed);
        }

        Color("Main color", profile.ColorHex, value => _profiles.Save(_profiles.Local.Nickname, value));
        Color("Second color", profile.GradientColor, value =>
            _profiles.Save(_profiles.Local.Nickname, _profiles.Local.ColorHex, gradientColor: value));
        string[] extra = profile.ExtraColors ?? Array.Empty<string>();
        for (int index = 0; index < extra.Length; index++)
        {
            int slot = index;
            Color("Color " + (index + 3), extra[index], value =>
            {
                string[] colors = (_profiles.Local.ExtraColors ?? Array.Empty<string>()).ToArray();
                if (slot >= colors.Length)
                {
                    return;
                }

                colors[slot] = value;
                _profiles.Save(_profiles.Local.Nickname, _profiles.Local.ColorHex, extraColors: colors);
            });
        }

        if (extra.Length < PlayerProfile.ExtraColorLimit)
        {
            _ui.RowButton(Line(), "Add gradient color", () =>
            {
                _profiles.Save(_profiles.Local.Nickname, _profiles.Local.ColorHex,
                    extraColors: (_profiles.Local.ExtraColors ?? Array.Empty<string>()).Append("#FFFFFF").ToArray());
                OpenStyle();
            });
        }

        if (extra.Length > 0)
        {
            _ui.RowButton(Line(), "Remove last gradient color", () =>
            {
                string[] colors = _profiles.Local.ExtraColors ?? Array.Empty<string>();
                _profiles.Save(
                    _profiles.Local.Nickname,
                    _profiles.Local.ColorHex,
                    extraColors: colors.Take(Math.Max(0, colors.Length - 1)).ToArray());
                OpenStyle();
            });
        }

        RectTransform speed = Line();
        Text caption = Text(speed, "Speed: " + profile.ColorSpeed.ToString("0.0"));
        GameUi.Area(caption.rectTransform, 0f, 0f, 0.44f, 1f);
        Slider slider = _ui.Slider(speed, profile.ColorSpeed, value =>
        {
            caption.text = "Speed: " + value.ToString("0.0");
            _profiles.Save(_profiles.Local.Nickname, _profiles.Local.ColorHex, colorSpeed: value);
        });
        GameUi.Area(slider.GetComponent<RectTransform>(), 0.46f, 0.15f, 0.98f, 0.85f);
        slider.minValue = 0.1f;
        slider.maxValue = 5f;
        slider.SetValueWithoutNotify(profile.ColorSpeed);
        _ui.RowButton(Line(), "Reverse animation: " + (profile.Reverse ? "ON" : "OFF"), () =>
        {
            _profiles.Save(_profiles.Local.Nickname, _profiles.Local.ColorHex, reverse: !_profiles.Local.Reverse);
            OpenStyle();
        });
        _ui.Height(scroll.content, y);
        Button done = Button(panel, "Done", () =>
        {
            _picker.Close();
            _choices.Close();
            Object.Destroy(_style.gameObject);
            _style = null;
            _stylePreview = null;
        }, true);
        GameUi.Area(done.GetComponent<RectTransform>(), 0.05f, 0.035f, 0.95f, 0.11f);
    }

    private void JoinCode()
    {
        CommitName();
        LobbyRoom[] rooms = _session.Directory.Find(_code.text);

        if (rooms.Length == 1)
        {
            ProfileGroup = rooms[0].Group;
            _message = null;
            _join(rooms[0]);
        }
        else if (rooms.Length == 0 && !string.IsNullOrWhiteSpace(_code.text))
        {
            _message = null;
            _lookup(_code.text.Trim());
        }
        else
        {
            _message = rooms.Length == 0
                ? "Enter a room code."
                : "Several rooms share this name. Choose a room from the list.";
        }
    }
}
