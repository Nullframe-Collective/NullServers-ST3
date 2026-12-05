using Il2CppInterop.Runtime;
using MelonLoader.Utils;
using NullServers.Network;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class ChatLogMenu
{
    internal static ChatLogMenu Current { get; private set; }

    private const int PageSize = 100;
    private readonly PauseMenu _pause;
    private readonly ChatHistory _history;
    private GameUi _ui;
    private RectTransform _root;
    private ScrollRect _scroll;
    private Text _summary;
    private Text _status;
    private Button _previous;
    private Button _next;
    private string _room;
    private string _message;
    private int _page;
    private int _shown = -1;
    private float _refresh;
    private bool _follow = true;
    private Task<string> _save;
    private bool _refreshing;
    private readonly List<Text> _rows = new();

    internal ChatLogMenu(PauseMenu pause, ChatHistory history)
    {
        Current = this;
        _pause = pause;
        _history = history;
    }

    internal void Open()
    {
        if (!_pause.Hide(this))
        {
            return;
        }

        _room = _history.Room;
        _ui = new GameUi(_pause.Settings);
        _root = GameUi.Rect("ChatLog", _pause.Root);
        _ui.Image(_root, new Color(0.075f, 0.085f, 0.11f, 0.99f));
        Text title = _ui.Label(_root, "Chat log", 42);
        GameUi.Area(title.rectTransform, 0.08f, 0.84f, 0.92f, 0.93f);
        _summary = _ui.Label(_root, "", 22);
        _summary.supportRichText = false;
        GameUi.Area(_summary.rectTransform, 0.08f, 0.76f, 0.92f, 0.83f);
        _scroll = _ui.Scroll(_root, "Messages");
        _scroll.onValueChanged.AddListener(DelegateSupport.ConvertDelegate<UnityAction<Vector2>>(new Action<Vector2>(_ =>
        {
            if (!_refreshing && _scroll.verticalNormalizedPosition > 0.02f)
            {
                _follow = false;
            }
        })));
        _rows.Clear();
        GameUi.Area(_scroll.GetComponent<RectTransform>(), 0.08f, 0.24f, 0.92f, 0.75f);
        _previous = LogButton("Previous", () =>
        {
            _page = Math.Max(0, _page - 1);
            _follow = false;
            Refresh();
        });
        GameUi.Area(_previous.GetComponent<RectTransform>(), 0.08f, 0.16f, 0.29f, 0.22f);
        _next = LogButton("Next", () =>
        {
            _page = Math.Min(LastPage, _page + 1);
            _follow = _page == LastPage;
            Refresh();
        });
        GameUi.Area(_next.GetComponent<RectTransform>(), 0.3f, 0.16f, 0.51f, 0.22f);
        Button latest = LogButton("Latest", () =>
        {
            _follow = true;
            _page = LastPage;
            Refresh();
        });
        GameUi.Area(latest.GetComponent<RectTransform>(), 0.52f, 0.16f, 0.73f, 0.22f);
        Button save = LogButton("Save .txt", Save);
        GameUi.Area(save.GetComponent<RectTransform>(), 0.74f, 0.16f, 0.92f, 0.22f);
        Button back = LogButton("BACK", Close);
        GameUi.Area(back.GetComponent<RectTransform>(), 0.08f, 0.06f, 0.29f, 0.13f);
        _status = _ui.Label(_root, "", 21);
        _status.supportRichText = false;
        GameUi.Area(_status.rectTransform, 0.31f, 0.04f, 0.92f, 0.14f);
        _follow = true;
        _page = LastPage;
        Refresh();
        _root.SetAsLastSibling();
    }

    private Button LogButton(string label, Action clicked)
    {
        Button button = _ui.Button(_root, label, clicked);
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.16f, 0.19f, 0.24f, 1f);
        colors.highlightedColor = colors.selectedColor = new Color(0.24f, 0.29f, 0.36f, 1f);
        colors.pressedColor = new Color(0.1f, 0.13f, 0.17f, 1f);
        colors.disabledColor = new Color(0.12f, 0.14f, 0.18f, 0.5f);
        button.colors = colors;
        return button;
    }

    private int LastPage => Math.Max(0, (_history.Count - 1) / PageSize);

    private void Refresh(bool reset = true)
    {
        _refreshing = true;
        float position = _scroll.verticalNormalizedPosition;
        _page = Math.Clamp(_page, 0, LastPage);
        _shown = _history.Count;
        _summary.text = $"Messages received since joining this room: {_shown} · Page {_page + 1} / {LastPage + 1}";
        _previous.interactable = _page > 0;
        _next.interactable = _page < LastPage;
        ChatHistory.Entry[] entries = _history.Page(_page * PageSize, PageSize);

        while (_rows.Count < entries.Length)
        {
            Text text = _ui.Label(_scroll.content, "", 22);
            text.supportRichText = false;
            _rows.Add(text);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].gameObject.SetActive(i < entries.Length);
            if (i >= entries.Length)
            {
                continue;
            }

            _rows[i].text = entries[i].Line;
            _ui.SetRow(_rows[i].rectTransform, i * 72f, 72f);
        }

        Canvas.ForceUpdateCanvases();
        float y = 0f;

        for (int i = 0; i < entries.Length; i++)
        {
            Text text = _rows[i];
            float height = Mathf.Max(34f * _ui.Unit, text.preferredHeight + 12f * _ui.Unit) / _ui.Unit;
            _ui.SetRow(text.rectTransform, y, height);
            y += height + 8f;
        }

        _ui.Height(_scroll.content, y);
        Canvas.ForceUpdateCanvases();
        _scroll.verticalNormalizedPosition = (_follow, reset) switch
        {
            (true, _) => 0f,
            (_, true) => 1f,
            _ => position
        };
        _refreshing = false;
    }

    private void Save()
    {
        if (_save != null)
        {
            return;
        }

        _message = "Saving chat log...";
        _save = _history.Save(Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "ChatLogs"));
    }

    internal void Update()
    {
        if (_save?.IsCompleted == true)
        {
            try
            {
                _message = "Saved: " + _save.GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                _message = "Cannot save chat log: " + exception.GetBaseException().Message;
            }

            _save = null;
        }

        if (!_root)
        {
            return;
        }

        if (!_pause.Available || !_pause.Menu.IsPaused || _history.Room != _room)
        {
            Close();
            return;
        }

        _status.text = _message ?? _history.Error ?? "The log is cleared when you leave. Saved .txt files are kept.";
        if (Time.unscaledTime < _refresh || _history.Count == _shown)
        {
            return;
        }

        _refresh = Time.unscaledTime + 0.25f;
        if (_follow)
        {
            _page = LastPage;
        }

        Refresh(false);
    }

    private void Close()
    {
        if (_root)
        {
            _root.gameObject.SetActive(false);
            Object.Destroy(_root.gameObject);
        }

        _root = null;
        _rows.Clear();
        _pause.Restore(this);
    }
}
