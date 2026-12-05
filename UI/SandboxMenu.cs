using System.Globalization;
using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Customization;
using NullServers.Network;
using NullServers.Players;
using NullServers.Room;
using NullServers.Sandbox;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private sealed class Sidebar
    {
        internal Volume Volume;
        internal GameUi Ui;
        internal RectTransform Root;
        internal RectTransform Content;
        internal (RectTransform Rect, Transform Parent, Vector2 Min, Vector2 Max, Vector2 Low, Vector2 High)[] Original;
        internal (int Selected, bool Admin, float Height) Layout = (-2, false, -1f);
        internal Image[] Images;
        internal Text[] Labels;
        internal (Color Image, Color Text) Normal = (Color.white, GameUi.Ink);
        internal (Color Image, Color Text) Selected = (new Color(0.48f, 0.48f, 0.48f), Color.white);
        internal bool Open;
    }

    private static SandboxMenu _instance;
    private readonly SandboxWorld _world;
    private readonly Dictionary<IntPtr, int> _categories = new();
    private readonly Dictionary<IntPtr, Sidebar> _sidebars = new();
    private readonly Dictionary<IntPtr, Toggle> _throwToggles = new();
    private readonly Dictionary<IntPtr, (RectTransform Rect, Vector2 Size, Vector2 Position, Vector3 Scale)> _footerOriginal = new();
    private readonly Dictionary<IntPtr, int> _selectedCategories = new();
    private readonly ConsoleTheme _theme = new();
    private readonly Dictionary<IntPtr, Toggle> _consoleToggles = new();
    private float _consoleScanAt;
    private (Volume Volume, int State, float Until) _consolePending;
    private readonly HashSet<IntPtr> _forcedConsoles = new();
    private readonly Dictionary<IntPtr, GameObject> _overlays = new();
    private readonly Dictionary<IntPtr, Button> _removeAll = new();
    private readonly List<Text> _themeLabels = new();
    private bool _themeDirty;
    private int _aimedCorpse;
    private int _assetRevision = -1;
    private readonly List<(GameObject Object, bool Active)> _hidden = new();
    private readonly List<(RawImage Image, SandboxAssets.Entry Entry)> _icons = new();
    private readonly List<(RawImage Image, string Resource)> _weaponIcons = new();
    private readonly List<(Button Button, PlayerCommand Command, string Name)> _actions = new();
    private readonly List<(Text Text, Func<string> Label)> _liveLabels = new();
    private float _liveAt;
    private Volume _volume;
    private RoomMultiplayerMenu _roomMenu;
    private GameUi _ui;
    private RectTransform _panel;
    private RectTransform _body;
    private RectTransform _catalog;
    private RectTransform _players;
    private RectTransform _palette;
    private RectTransform _wheel;
    private RectTransform _marker;
    private RectTransform _hudRoot;
    private Text _status;
    private Text _selection;
    private Text _count;
    private Text _hud;
    private InputField[] _position;
    private InputField[] _size;
    private InputField[] _angles;
    private InputField _hex;
    private Button _colorButton;
    private Button _physics;
    private Button _effects;
    private Action<string> _paletteChanged;
    private string _color = "#FFFFFF";
    private string _texture = "";
    private string _search = "";
    private string _roster;
    private bool _dynamic;
    private bool _effectsEnabled = true;
    private bool _refreshCatalog;
    private bool _wheelDragging;
    private float _refreshAt;
    private float _rosterAt;
    private float _hue;
    private float _saturation;
    private float _brightness = 1f;
    private int _tab = -1;
    private int _buildingTab;
    private int _filter;
    private int _target;
    private int _draftId = -1;

    internal SandboxMenu(SandboxWorld world)
    {
        _instance = this;
        _world = world;
    }

    private void HideNative(GameObject target)
    {
        if (!target || _hidden.Any(item => item.Object == target))
        {
            return;
        }

        _hidden.Add((target, target.activeSelf));
        target.SetActive(false);
    }

    private void Open(Volume volume, int tab)
    {
        if (!_world.Active || tab == 0 && !_world.IsAdmin || tab is 1 or 3 or 4 or 5 && Locked(volume))
        {
            return;
        }

        Close();
        _volume = volume;
        _tab = tab;
        _aimedCorpse = _world.Ragdolls.AimedCorpse(Camera.main);

        if (tab == 5 && !_weaponTargetReady)
        {
            _target = _world.LocalId;
            _allTargets = false;
            _weaponTargetReady = true;
        }

        if (tab is 3 or 4 && _npcAim && !_allNpcs)
        {
            _npcTarget = Sandbox.NpcSettings.Aimed();
        }

        if (tab == 1)
        {
            if (_world.Building.Draft == null && _world.Building.TargetId > 0)
            {
                _world.Building.SelectId(_world.Building.TargetId);
            }
        }

        _selectedCategories[volume.Pointer] = tab switch
        {
            2 => MusicCategory(volume),
            3 => NpcCategory(volume, false),
            4 => NpcCategory(volume, true),
            5 => SandboxWeapons.Category(volume),
            _ => _categories[volume.Pointer] + tab
        };
        _ui = new GameUi(volume);

        if (volume.AAGICMIPMDM != null)
        {
            foreach (RectTransform rect in volume.AAGICMIPMDM)
            {
                if (!rect)
                {
                    continue;
                }

                HideNative(rect.gameObject);
            }
        }

        if (_panel)
        {
            Object.Destroy(_panel.gameObject);
        }

        _panel = GameUi.Rect("SandboxPanel", volume.Panel);
        if (tab is not (3 or 4))
        {
            HideFooter(volume);
        }

        GameUi.Area(_panel, 0.29f, tab is 3 or 4 ? 0.115f : 0.025f, 0.95f, 0.88f);
        _ui.Image(_panel, new Color(0.94f, 0.95f, 0.97f, 0.98f));

        Text title = _ui.Label(_panel, tab switch
        {
            0 => "Advanced",
            1 => "Building",
            2 => "Music",
            3 => "Spawn AI",
            4 => "Play As…",
            _ => "Weapons"
        }, 32);
        title.fontStyle = FontStyle.Bold;
        _ui.SetRow(title.rectTransform, 8f, 48f, 18f, 18f);
        _status = _ui.Label(_panel, "", 19);

        GameUi.Area(_status.rectTransform, 0f, 0f, 1f, 0f);
        _status.rectTransform.offsetMin = new Vector2(18f, 7f) * _ui.Unit;
        _status.rectTransform.offsetMax = new Vector2(-18, 56f) * _ui.Unit;
        _body = GameUi.Rect("Page", _panel);
        _body.offsetMin = new Vector2(16f, 64f) * _ui.Unit;
        _body.offsetMax = new Vector2(-16, -66) * _ui.Unit;
        _world.Assets.Capture(_world.Volumes);
        _actions.Clear();
        _icons.Clear();
        _catalog = null;

        if (tab == 0)
        {
            Advanced();
        }
        else if (tab == 1)
        {
            Building();
        }
        else if (tab == 2)
        {
            MusicPage();
        }
        else if (tab == 5)
        {
            Weapons();
        }
        else
        {
            NpcPage(tab == 4);
        }

        _panel.SetAsLastSibling();
        _themeDirty = true;
    }

    private bool Locked(Volume volume) => !_world.IsHost
        && !_world.IsAdmin
        && volume
        && volume.ConsoleState?.Value != 1;

    private void Close()
    {
        ClearSavedPreviews();
        _musicSeekAt = _musicVolumeAt = 0f;
        ApplyPendingMusicControls();

        foreach (var item in _hidden)
        {
            if (!item.Object)
            {
                continue;
            }

            item.Object.SetActive(item.Active);
        }

        _hidden.Clear();
        _tab = -1;

        if (_panel)
        {
            _panel.gameObject.SetActive(false);
        }

        _palette = null;
        _wheelDragging = false;
    }

    private void CloseConsole()
    {
        Close();

        if (!_volume)
        {
            return;
        }

        _volume.BAEDNMFOFMG = false;
        _volume.Panel.gameObject.SetActive(false);
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    internal void Update()
    {
        RoomMultiplayerMenu room = RoomMultiplayerMenu.Current;
        if (room != _roomMenu)
        {
            ResetForNewRoom();
            _roomMenu = room;
        }

        if (!_world.Active)
        {
            RestoreFooter();
            Close();

            if (_hudRoot)
            {
                _hudRoot.gameObject.SetActive(false);
            }

            return;
        }

        ApplyPendingMusicControls();
        foreach (Volume volume in _world.Volumes)
        {
            if (!volume)
            {
                continue;
            }

            UpdateVolume(volume);
        }

        if (_tab >= 0 && !CanStayOpen())
        {
            Close();
        }

        if (_tab >= 0)
        {
            UpdateOpenTab();
        }

        Hud(_world.Hands.UsingTool && Cursor.lockState == CursorLockMode.Locked);
    }

    private void ResetForNewRoom()
    {
        _weaponTargetReady = false;
        _weaponTab = 0;
        Close();
        RestoreFooter();
        _categories.Clear();
        _selectedCategories.Clear();

        if (_hudRoot)
        {
            Object.Destroy(_hudRoot.gameObject);
        }

        _hudRoot = null;
        _hud = null;

        foreach (Sidebar sidebar in _sidebars.Values)
        {
            RestoreNativeButtons(sidebar);
        }

        _sidebars.Clear();
        if (_panel)
        {
            Object.Destroy(_panel.gameObject);
        }
    }

    private void UpdateVolume(Volume volume)
    {
        ThrowToggle(volume);
        if (!_volume)
        {
            _volume = volume;
        }

        if (!_sidebars.ContainsKey(volume.Pointer) && volume.ButtonTemplate &&
            volume.Categories != null && volume.CategoryButtons != null)
        {
            volume.OAODNHEPPPP();
        }

        if (!_sidebars.TryGetValue(volume.Pointer, out Sidebar sidebar))
        {
            return;
        }

        if (_throwToggles.TryGetValue(volume.Pointer, out Toggle toggle) && toggle)
        {
            toggle.interactable = _world.IsHost || _world.IsAdmin;
            toggle.SetIsOnWithoutNotify(_world.Environment.ThrowAnyone);
        }

        int music = MusicCategory(volume);
        if (music >= 0 && music < volume.CategoryButtons.Count)
        {
            Button button = volume.CategoryButtons[music]?.GetComponent<Button>();
            if (button)
            {
                button.interactable = true;
            }
        }

        int weapons = SandboxWeapons.Category(volume);
        if (weapons >= 0 && weapons < volume.CategoryButtons.Count)
        {
            Button button = volume.CategoryButtons[weapons]?.GetComponent<Button>();
            if (button)
            {
                button.interactable = !Locked(volume);
            }
        }

        LayoutSidebar(sidebar, _selectedCategories.GetValueOrDefault(volume.Pointer));
    }

    private bool CanStayOpen()
    {
        if (!_volume || !_volume.Panel.gameObject.activeInHierarchy)
        {
            return false;
        }

        if (_tab == 0 && !_world.IsAdmin)
        {
            return false;
        }

        if (_tab is 1 or 3 or 4 or 5 && Locked(_volume))
        {
            return false;
        }

        return true;
    }

    private void UpdateOpenTab()
    {
        if (_tab == 5 && !_world.IsAdmin && (_allTargets || _target != _world.LocalId || _weaponTab != 0))
        {
            _allTargets = false;
            _target = _world.LocalId;
            _weaponTab = 0;
            RebuildWeapons();
        }

        if (_status)
        {
            _status.text = _world.Status ?? "";
        }

        if (_tab is 0 or 5 && Time.unscaledTime >= _rosterAt)
        {
            _rosterAt = Time.unscaledTime + 0.25f;
            RefreshPlayers();
        }

        if (_tab == 2 && _musicStatus)
        {
            UpdateMusicPlayer();
            _musicStatus.text = _world.Music.Status ?? "No custom track playing.";
        }

        if (_tab == 5)
        {
            UpdateWeaponIcons();
        }

        if (_tab == 1)
        {
            UpdateBuildingTab();
            if (_mediaPreview && _world.Building.FirstSelected is { } selected)
            {
                _mediaPreview.texture = _world.Media.Preview(selected.Id);
            }
        }

        if (_palette && _wheel)
        {
            UpdatePaletteWheel();
        }

        UpdateLiveLabels();
    }

    private Button LiveButton(Transform row, Func<string> label, Action clicked, float left = 0f, float right = 1f)
    {
        Button button = _ui.RowButton(row, label(), clicked, left, right);
        _liveLabels.Add((button.GetComponentInChildren(Il2CppType.Of<Text>(), true).Cast<Text>(), label));
        return button;
    }

    private static string OnOff(string name, bool enabled) => name + (enabled ? ": ON" : ": OFF");

    private void UpdateLiveLabels()
    {
        if (Time.unscaledTime < _liveAt)
        {
            return;
        }

        _liveAt = Time.unscaledTime + 0.2f;
        _liveLabels.RemoveAll(item => !item.Text);

        foreach (var (text, label) in _liveLabels)
        {
            string value = label();
            if (text.text != value)
            {
                text.text = value;
            }
        }
    }

    internal void LateUpdate()
    {
        if (!_world.Active)
        {
            return;
        }

        bool input = Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0) || Input.anyKeyDown;
        foreach (Sidebar sidebar in _sidebars.Values.ToArray())
        {
            Volume volume = sidebar.Volume;
            if (!volume || !volume.Panel)
            {
                continue;
            }

            bool open = volume.Panel.gameObject.activeInHierarchy;
            bool opened = open && !sidebar.Open;
            sidebar.Open = open;
            if (!open)
            {
                continue;
            }

            int selected = _selectedCategories.GetValueOrDefault(volume.Pointer);
            if (opened)
            {
                RestorePage(volume, selected);
            }
            else
            {
                SampleCategories(sidebar, selected);
            }

            _theme.Apply(volume.Panel, opened || input || _themeDirty);
        }

        _themeDirty = false;
    }

    private void Hud(bool visible)
    {
        if (!_hudRoot && visible && _volume && _roomMenu)
        {
            _ui ??= new GameUi(_volume);
            _hudRoot = GameUi.Rect("BuildingHud", _roomMenu.transform);
            _hudRoot.SetParent(null, false);

            Canvas canvas = GameUi.Add<Canvas>(_hudRoot.gameObject);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;

            CanvasScaler scaler = GameUi.Add<CanvasScaler>(_hudRoot.gameObject);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            RectTransform box = GameUi.Rect("ToolHint", _hudRoot);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0f);
            box.pivot = new Vector2(0.5f, 0f);
            box.anchoredPosition = new Vector2(0f, 90f);
            box.sizeDelta = new Vector2(1180f, 64f);

            _ui.Image(box, new Color(0f, 0f, 0f, 0.6f), false);
            _hud = _ui.Label(box, "", 30, TextAnchor.MiddleCenter);
            Font slender = GameUi.SlenderFont();

            if (slender)
            {
                _hud.font = slender;
            }

            _hud.fontSize = 30;
            _hud.color = new Color(0.93f, 0.93f, 0.93f);
            Shadow shadow = GameUi.Add<Shadow>(_hud.gameObject);
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(2f, -2f);
        }

        if (!_hudRoot || !_hud)
        {
            return;
        }

        _hudRoot.gameObject.SetActive(visible);
        if (!visible)
        {
            return;
        }

        _hud.text = _world.Living.Local is { } living ? living.Locked
            ? "Held by an administrator"
            : "Press Space to escape: " + living.Escapes + " / " + CarryRules.EscapeTaps :
            _world.Hands.Holding > 0 ? "E: drop   |   LMB: throw   |   R + mouse: rotate   |   Wheel: distance   |   RMB: freeze prop" :
            _world.Building.Selecting ? "Select object   |   Aim at a placed object and left-click   |   ~: cancel" :
            _world.Building.Editing ? "Selected #"
                + _world.Building.SelectedId
                + "   |   Z: delete   |   Building > Edit selected   |   ~: cancel" :
            _world.Building.Placing ? "Building   |   LMB: place   |   Q/E: rotate   |   Shift: pitch   |   Alt: roll   |   RMB: cancel" :
            "Empty hands   |   LMB: select   |   Shift + LMB: add/remove selection   |   E: carry a nearby object";
        if (_world.Hands.Holding <= 0 && _world.Living.Local == null)
        {
            _hud.text = _world.Building.Tool + "  [F6]  |  Grid [F7]  |  " + _hud.text;
        }
    }
}
