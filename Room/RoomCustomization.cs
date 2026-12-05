using Il2Cpp;
using Il2CppFishNet.Transporting.Relay;
using NullServers.Network;
using NullServers.UI;
using UnityEngine;

namespace NullServers.Room;

internal sealed class RoomCustomization
{
    private static RoomCustomization _instance;
    private readonly RelaySession _session;
    private readonly RoomOptions _options;
    private readonly ColorPicker _picker;
    private LobbyMenu _listMenu;
    private RelayRoomInfo _drawingRoom;
    private RelayRoomInfo _joinRoom;
    private bool _drawingMode;
    private int _nextRoom;
    private string _colorInput = "#FFFFFF";
    private GUIStyle _labelStyle;
    private GUIStyle _centerStyle;
    private GUIStyle _hintStyle;
    private GUIStyle _inputStyle;
    private GUIStyle _previewStyle;
    private float _nativeSize;
    private Rect _nativeSlider;
    private LobbyMenu _hostMenu;
    private Rect _settingsPanel;
    private Rect _settingsViewport;
    private Vector2 _settingsScroll;
    private float _settingsContentWidth;
    private bool _modeScrollOpen;
    private float _settingsBottom;
    private bool _compactSettings;
    private bool _ownControl;
    private GUIStyle _toggleStyle;
    private float _toggleHeight;
    private string _toggleText;
    private float _toggleX = float.NaN;
    private float _settingsSectionY;
    private float _settingsSectionHeight;
    private LobbyMenu _nameMenu;

    internal RoomCustomization(RelaySession session, RoomOptions options, ColorPicker picker)
    {
        _instance = this;

        _session = session;
        _options = options;
        _picker = picker;
    }

    private void DrawOptions(LobbyMenu menu)
    {
        if (_settingsPanel.width <= 0f || !_session.IsNullFrame || menu.IsCreatingRoom)
        {
            return;
        }

        (int fontSize, float row, float padding) = Metrics();
        if (_labelStyle == null)
        {
            _labelStyle = MenuUi.TextStyle(menu.Skin.customStyles[0]);
            _centerStyle = MenuUi.TextStyle(_labelStyle, alignment: TextAnchor.MiddleCenter);
            _hintStyle = MenuUi.TextStyle(_labelStyle, richText: true, alignment: TextAnchor.MiddleCenter);
            _hintStyle.normal.textColor = new Color(0.7f, 0.7f, 0.7f);
            _inputStyle = MenuUi.TextStyle(GUI.skin.textField, alignment: TextAnchor.MiddleCenter);
            _previewStyle = MenuUi.TextStyle(_labelStyle, richText: true, alignment: TextAnchor.MiddleCenter, wordWrap: true);
        }

        _labelStyle.fontSize = _centerStyle.fontSize = _previewStyle.fontSize = fontSize;
        _inputStyle.fontSize = Mathf.RoundToInt(fontSize * 0.7f);
        _hintStyle.fontSize = Mathf.RoundToInt(fontSize * 0.6f);

        float width = _settingsContentWidth;
        float y = (_compactSettings ? _settingsBottom : _settingsPanel.yMax) - _settingsViewport.y + padding;
        var sections = GameSettingsExtensions.Measure(menu, width, row, padding);
        bool inserted = _settingsSectionY >= 0f;
        float contentHeight = y + (inserted ? 0f : sections.Sum(section => section.Height) + PlayerLimitHeight(row)) + row * 5.5f;
        Color oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;

        GUI.color = Color.white;
        GUI.enabled = oldEnabled && !_session.IsSwitching;

        _settingsScroll.y = Mathf.Clamp(_settingsScroll.y, 0f, Mathf.Max(0f, contentHeight - _settingsViewport.height));
        Rect content = new(0f, 0f, width, contentHeight);
        _settingsScroll = GUI.BeginScrollView(_settingsViewport, _settingsScroll, content, false, true,
            GUI.skin.horizontalScrollbar, GUI.skin.verticalScrollbar, GUIStyle.none);

        try
        {
            if (menu.IsModeListOpen)
            {
                return;
            }

            float sectionY = inserted ? _settingsSectionY - _settingsViewport.y : y;
            foreach (var section in sections)
            {
                section.Draw(menu, new Rect(0f, sectionY, width, section.Height), row, padding);
                sectionY += section.Height;
            }

            sectionY = DrawPlayerLimit(width, padding, row, sectionY);
            if (!inserted)
            {
                y = sectionY;
            }

            if (_session.IsNullFrame)
            {
                y = DrawGuests(width, padding, row, y);
            }
            y = DrawNameColor(menu, width, padding, row, y);
            DrawNamePreview(menu, width, padding, row, y);
        }
        finally
        {
            GUI.EndScrollView();
            GUI.color = oldColor;
            GUI.enabled = oldEnabled;
        }
    }

    private (int FontSize, float Row, float Padding) Metrics()
    {
        int fontSize = Mathf.RoundToInt(_nativeSize > 0f ? _nativeSize : Mathf.Max(13f, Screen.height / 30f));
        return (fontSize, fontSize * 1.75f, fontSize * 0.5f);
    }

    private static float PlayerLimitHeight(float row) => row * 2f;

    private Rect SliderRect(float width, float padding, float row, float y) => _nativeSlider.width > 0f
        ? new Rect(_nativeSlider.x, y, _nativeSlider.width, _nativeSlider.height)
        : new Rect(padding, y, width - padding * 2f, row);

    private float DrawPlayerLimit(float width, float padding, float row, float y)
    {
        Rect track = SliderRect(width, padding, row, y + row);
        GUI.Label(
            new Rect(track.x - row, y, track.width + row * 2f, row),
            "Max Players: " + _options.MaxPlayers,
            _centerStyle);
        float slider = GUI.HorizontalSlider(track, _options.MaxPlayers, 1f, RoomOptions.PlayerLimit);
        _options.MaxPlayers = Math.Clamp(Mathf.RoundToInt(slider), 1, RoomOptions.PlayerLimit);
        return y + PlayerLimitHeight(row);
    }

    private float DrawGuests(float width, float padding, float row, float y)
    {
        if (_toggleStyle == null || _toggleText == null)
        {
            return y;
        }

        float height = Mathf.Max(row, _toggleHeight);
        string mark = _options.AllowGuests ? "<color=green>☑</color>" : "☐";
        string text = _toggleText
            .Replace("<color=green>☑</color>", "\u0001")
            .Replace("☐", "\u0001")
            .Replace("Mute Guests", "Allow Guests (no Nullframe account)")
            .Replace("\u0001", mark);
        _ownControl = true;
        try
        {
            float x = float.IsNaN(_toggleX) ? padding : _toggleX;
            _options.AllowGuests = GUI.Toggle(
                new Rect(x, y, width - x - padding, height),
                _options.AllowGuests,
                text,
                _toggleStyle);
        }
        finally
        {
            _ownControl = false;
        }

        return y + height + row * 0.3f;
    }

    internal static void SeeToggle(string text)
    {
        if (text != null && text.Contains("Mute Guests", StringComparison.Ordinal) && _instance != null)
        {
            _instance._toggleText = text;
        }
    }

    private float DrawNameColor(LobbyMenu menu, float width, float padding, float row, float y)
    {
        float innerWidth = width - padding * 2f;
        float box = row * 0.75f;
        float boxY = y + (row - box) * 0.5f;
        GUI.Label(new Rect(padding, y, innerWidth * 0.55f, row), "Room Name Color", _labelStyle);
        GUI.SetNextControlName("NameColor");

        _colorInput = GUI.TextField(
            new Rect(width * 0.58f, boxY, width * 0.35f - box - padding, box),
            _colorInput,
            7,
            _inputStyle);
        if (RoomOptions.IsValidColor(_colorInput))
        {
            _options.NameColor = _colorInput.ToUpperInvariant();
        }
        else if (GUI.GetNameOfFocusedControl() != "NameColor")
        {
            _colorInput = _options.NameColor;
        }

        Rect swatch = new(width * 0.93f - box, boxY, box, box);
        if (ColorPicker.Swatch(swatch, _options.NameColor))
        {
            Rect anchor = new(
                _settingsViewport.x + swatch.x,
                _settingsViewport.y + swatch.y - _settingsScroll.y,
                box,
                box);
            Action<string> updateColor = color => _colorInput = _options.NameColor = color;
            RoomName.TryParse(_options.DisplayName ?? menu.RoomName, out _, out string sample, out _);
            _picker.Open(anchor, _options.NameColor, updateColor, updateColor, sample ?? "Room Name");
        }

        return y + row;
    }

    private void DrawNamePreview(LobbyMenu menu, float width, float padding, float row, float y)
    {
        float innerWidth = width - padding * 2f;
        Rect preview = new(padding, y, innerWidth, row * 1.2f);
        if (RoomName.TryParse(_options.DisplayName ?? menu.RoomName, out _, out string display, out string error))
        {
            GUI.Label(
                preview,
                $"<color={_options.NameColor}>{display}</color>  1/{_options.MaxPlayers}",
                _previewStyle);
        }
        else
        {
            GUI.Label(preview, error, _labelStyle);
        }

        GUI.Label(
            new Rect(padding, y + row * 1.2f, innerWidth, row * 0.7f),
            "Partial color: <color=#FF5555>Red</color> White",
            _hintStyle);
    }

    private void SeeNativeSize(string text)
    {
        if (text == null || !text.StartsWith("<size=", StringComparison.Ordinal))
        {
            return;
        }

        int end = text.IndexOf('>');
        if (end > 6 && float.TryParse(text.AsSpan(6, end - 6).ToString().Replace(',', '.'),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float size)
            && size >= 10f && size <= 120f && text.IndexOf("Map Size", StringComparison.Ordinal) < 0
            && text.IndexOf("Game Mode", StringComparison.Ordinal) < 0)
        {
            _nativeSize = size;
        }
    }

    internal static bool OwnsSettings(LobbyMenu menu) =>
        _instance != null && menu && _instance._session.IsNullFrame &&
        !menu.BJKEDLMLOIE && _instance._session.Relay &&
        !_instance._session.Relay.OfflineMode && !menu.IsCreatingRoom;

    internal static void BeforeHostMenu(LobbyMenu __instance)
    {
        RoomCustomization instance = _instance;
        instance._hostMenu = OwnsSettings(__instance) ? __instance : null;

        instance._settingsPanel = default;

        if (instance._hostMenu && instance._nameMenu != __instance)
        {
            instance._nameMenu = __instance;
            instance._options.DisplayName = __instance.RoomName;
        }
    }

    internal static void BeforeHostName(
        Rect __0,
        ref string __1,
        ref int __2,
        GUIStyle __3,
        out (bool Active, bool RichText) __state)
    {
        __state = (_instance._hostMenu && __0.x < Screen.width * 0.5f && __0.y < Screen.height * 0.3f, __3.richText);
        if (!__state.Active)
        {
            return;
        }

        __1 = _instance._options.DisplayName ?? __1;
        __2 = RoomName.MaxDisplayBytes;
        __3.richText = false;
    }

    internal static void AfterHostName(ref string __result, (bool Active, bool RichText) __state)
    {
        if (!__state.Active)
        {
            return;
        }

        _instance._options.DisplayName = __result;
        __result = RoomName.TryParse(__result, out var plain, out _, out _) ? plain : _instance._hostMenu.RoomName;
    }

    internal static void EndHostName(GUIStyle __3, (bool Active, bool RichText) __state)
    {
        if (__state.Active)
        {
            __3.richText = __state.RichText;
        }
    }

    internal static void BeforeSettingsPanel(Rect __0)
    {
        RoomCustomization instance = _instance;
        if (!instance._hostMenu || __0.x < Screen.width * 0.5f || __0.height < Screen.height * 0.5f)
        {
            return;
        }

        instance._settingsPanel = __0;

        float padding = Mathf.Max(6f, Screen.width * 0.006f);
        float header = Mathf.Max(24f, Screen.height * 0.05f);
        instance._settingsViewport = new Rect(
            __0.x + padding,
            __0.y + header,
            __0.width - padding * 2f,
            __0.height - header - padding);

        instance._settingsContentWidth = instance._settingsViewport.width - Mathf.Max(
            16f,
            GUI.skin.verticalScrollbar.fixedWidth) - 4f;
        instance._settingsBottom = instance._settingsViewport.y;
        instance._settingsSectionY = -1f;
        (_, float row, float spacing) = instance.Metrics();
        instance._settingsSectionHeight = GameSettingsExtensions.Measure(instance._hostMenu,
            instance._settingsContentWidth, row, spacing).Sum(section => section.Height) + PlayerLimitHeight(row);
        instance._compactSettings = true;
    }

    internal static void BeforeSettingsControl(
        ref Rect __0,
        out bool __state,
        System.Reflection.MethodBase __originalMethod = null)
    {
        RoomCustomization instance = _instance;
        if (instance._ownControl)
        {
            __state = false;
            return;
        }

        __state = instance._hostMenu &&
            !instance._modeScrollOpen &&
            instance._settingsPanel.width > 0f &&
            __0.x >= instance._settingsPanel.x - 1f &&
            __0.xMax <= instance._settingsPanel.xMax + 1f &&
            __0.y >= instance._settingsViewport.y &&
            __0.yMax <= instance._settingsPanel.yMax + 1f;

        if (!__state)
        {
            return;
        }

        if (__originalMethod?.Name == nameof(GUI.Toggle))
        {
            instance._toggleStyle = new GUIStyle(GUI.skin.toggle);
            instance._toggleHeight = __0.height;
        }

        if (instance._compactSettings && !instance._hostMenu.IsModeListOpen)
        {
            if (__originalMethod?.Name == nameof(GUI.Toggle))
            {
                instance._settingsSectionY = instance._settingsBottom + Mathf.Max(8f, Screen.width * 0.01f);
                __0.y = instance._settingsSectionY + instance._settingsSectionHeight;
            }

            instance._settingsBottom = Mathf.Max(instance._settingsBottom, __0.yMax);
        }

        Rect clip = instance._settingsViewport;
        clip.width = instance._settingsContentWidth;
        GUI.BeginGroup(clip);

        __0.position -= instance._settingsViewport.position + instance._settingsScroll;
        if (__originalMethod?.Name == nameof(GUI.Toggle))
        {
            instance._toggleX = __0.x;
        }
        else if (__originalMethod?.Name == nameof(GUI.HorizontalSlider))
        {
            instance._nativeSlider = __0;
        }
    }

    internal static void AfterSettingsControl(bool __state)
    {
        if (__state)
        {
            GUI.EndGroup();
        }
    }

    internal static void BeforeModeScrollView(ref Rect __0, ref Rect __2)
    {
        RoomCustomization instance = _instance;
        if (!instance._hostMenu ||
            !instance._hostMenu.IsModeListOpen ||
            instance._settingsPanel.width <= 0f ||
            __0.x < instance._settingsPanel.x ||
            __0.x >= instance._settingsPanel.xMax)
        {
            return;
        }

        Rect clip = instance._settingsViewport;
        clip.width = instance._settingsContentWidth;
        GUI.BeginGroup(clip);

        __0.position -= clip.position + instance._settingsScroll;
        __0.width = Mathf.Min(__0.width, clip.width - __0.x);
        __0.height = Mathf.Max(1f, Mathf.Min(__0.height, clip.height - __0.y));
        __2.width = __0.width - Mathf.Max(16f, GUI.skin.verticalScrollbar.fixedWidth);

        instance._modeScrollOpen = true;
    }

    internal static void AfterModeScrollView()
    {
        if (!_instance._modeScrollOpen)
        {
            return;
        }

        _instance._modeScrollOpen = false;
        GUI.EndGroup();
    }

    internal static void AfterHostMenu(LobbyMenu __instance)
    {
        _instance._hostMenu = null;
        _instance.DrawOptions(__instance);
    }

    internal static void EndHostMenu()
    {
        _instance._hostMenu = null;
    }

    internal static void BeforeRoomBrowser(LobbyMenu __instance)
    {
        _instance._listMenu = _instance._session.IsNullFrame && !__instance.BJKEDLMLOIE ? __instance : null;
        _instance._nextRoom = 0;
        _instance._drawingRoom = null;
        _instance._joinRoom = null;
        _instance._drawingMode = false;
    }

    internal static void AfterRoomBrowser()
    {
        _instance._listMenu = null;
        _instance._drawingRoom = null;
        _instance._joinRoom = null;
        _instance._drawingMode = false;
    }

    internal static void AfterJoinButton(string text, ref bool pressed)
    {
        RoomCustomization instance = _instance;
        if (!instance._listMenu || !instance._session.IsNullFrame)
        {
            return;
        }

        RoomJoin.Handle(instance._listMenu, instance._joinRoom, text, ref pressed);
    }

    internal static void BeforeLabel(ref Rect __0, ref string __1, out bool __state)
    {
        BeforeSettingsControl(ref __0, out __state);
        if (__state)
        {
            _instance.SeeNativeSize(__1);
        }

        RoomCustomization instance = _instance;
        if (!instance._listMenu || !instance._session.IsNullFrame || string.IsNullOrEmpty(__1))
        {
            return;
        }

        var rooms = instance._listMenu.Rooms;
        if (rooms == null)
        {
            return;
        }

        if (__0.x == 0f && __1.StartsWith("<size=", StringComparison.Ordinal))
        {
            instance._joinRoom = null;

            while (instance._nextRoom < rooms.Count && rooms[instance._nextRoom] == null)
            {
                instance._nextRoom++;
            }

            if (instance._nextRoom >= rooms.Count)
            {
                return;
            }

            RelayRoomInfo room = rooms[instance._nextRoom];

            if (!RoomLabels.TryFormatName(
                __1,
                room.Name,
                instance._session.GetRoomNameColor(room.Id),
                out var formatted,
                RoomName.ReadDisplay(room.RoomData, room.Name)))
            {
                return;
            }

            instance._nextRoom++;
            instance._drawingRoom = room;
            instance._joinRoom = room;
            instance._drawingMode = true;
            __1 = formatted;

            return;
        }

        if (instance._drawingRoom == null)
        {
            return;
        }

        if (instance._drawingMode && __0.x == __0.width && __1.StartsWith("<size=", StringComparison.Ordinal))
        {
            __1 = RoomLabels.FormatGameMode(__1, instance._drawingRoom.RoomData);
            instance._drawingMode = false;
            return;
        }

        string countLabel = RoomLabels.FormatPlayerCount(
            __1,
            instance._drawingRoom.PlayerCount,
            instance._drawingRoom.MaxPlayers);

        if (countLabel != __1)
        {
            __1 = countLabel;
            instance._drawingRoom = null;
            instance._drawingMode = false;
        }
    }
}
