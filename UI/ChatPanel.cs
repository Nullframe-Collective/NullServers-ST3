using Il2Cpp;
using NullServers.Customization;
using NullServers.Network;
using NullServers.Players;
using NullServers.Room;
using NullServers.Server;
using UnityEngine;

namespace NullServers.UI;

internal sealed class ChatPanel : IDisposable
{
    private sealed record Entry(string Name, string Message, float At, string[] Images);

    private const float Padding = 6f;
    private const float Gap = 3f;

    private static ChatPanel _instance;
    private static DrawPlayerName _nativeLabel;
    private static bool _nativeEnemy;
    private readonly PlayerProfiles _profiles;
    private readonly RelaySession _session;
    private readonly ServerControl _control;
    private readonly List<Entry> _history = new();
    private readonly List<(ChatMessageView View, Entry Entry)> _uiMessages = new();
    private readonly SkinTextures _images = new(cacheLimit: 32L * 1024 * 1024);

    internal ChatHistory Log { get; } = new();

    private readonly PlayerNameplates _nameplates;
    private GUIStyle _style;
    private readonly TextGenerator _measure = new();
    private Vector2 _scroll;
    private bool _followNewest = true;
    private string _room;
    private int _menuFrame = -1;
    private int _wheelFrame = -1;
    private bool _menuOpen;
    private IntPtr _inputChat;
    private bool _drawTyping;
    private bool _pendingTyping;
    private bool _hasPendingTyping;
    private bool _drawNative;

    internal ChatPanel(RelaySession session, ServerControl control, PlayerProfiles profiles)
    {
        _instance = this;
        _session = session;
        _control = control;
        _profiles = profiles;
        _nameplates = new PlayerNameplates(profiles);
    }

    private bool Active => !_session.IsSwitching && _session.Relay && _session.Relay.CurrentRoom != null;

    private static ChatOptions Options => _instance._control.Access.Environment.Chat ?? ChatOptions.Default;

    internal static void AfterAddMessage(MultiplayerChat chat, string message)
    {
        ChatPanel panel = _instance;
        var messages = chat ? chat.IDGEDPHKOPH : null;
        if (!panel.Active || messages == null || messages.Count == 0)
        {
            return;
        }

        panel.RoomChanged(panel._session.Relay.CurrentRoom.Id);
        var newest = messages[messages.Count - 1];
        panel.Log.EnsureRoom(panel._session.Relay.CurrentRoom.Id);
        panel.Log.Add(DateTimeOffset.UtcNow, newest.EDBNBLKKJOL?.Trim()
            .TrimEnd(':')
            .Trim() ?? "", message ?? newest.HMPMPMEGFBN ?? "");

        string name = newest.EDBNBLKKJOL?.Trim().TrimEnd(':').Trim() ?? "";
        string text = message ?? newest.HMPMPMEGFBN ?? "";
        Entry entry = new(name, text, Time.unscaledTime, ChatMedia.Images(text));
        var rows = chat.UiMessages;
        if (rows != null && rows.Count > 0)
        {
            ChatMessageView view = new(rows[rows.Count - 1]);
            if (view.Alive)
            {
                panel._uiMessages.Add((view, entry));
                view.Update(Line(entry), Options.ShowImages ? entry.Images : Array.Empty<string>(), panel._images);
            }
        }

        if (Options.NativeStyle)
        {
            newest.HMPMPMEGFBN = Options.AllowRichText
                ? ChatMarkup.Format(ChatRolePlay.Plain(message))
                : ChatRolePlay.Escape(ChatRolePlay.Plain(message));
            return;
        }

        panel._history.Add(entry);

        if (panel._history.Count > ChatOptions.History)
        {
            panel._history.RemoveAt(0);
        }

        messages.Clear();
    }

    internal static void BeforeServerMessage(ref string message)
    {
        if (!_instance._control.CanManage)
        {
            return;
        }

        message = ChatRolePlay.Command(message, Options.RolePlay, maximum => UnityEngine.Random.Range(0, maximum));
    }

    internal static bool DrawingNativeInput { get; set; }

    internal static void RepairInputCursor(TextEditor editor)
    {
        if (editor?.m_TextEditing is not { } editing)
        {
            return;
        }

        editor.UpdateTextHandle();
        int length = editing.text?.Length ?? 0;
        if ((uint)editing.stringCursorIndex > (uint)length || (uint)editing.stringSelectIndex > (uint)length)
        {
            editing.cursorIndexNoValidation = 0;
            editing.selectIndexNoValidation = 0;
        }
    }

    internal static bool BeforeNativeGui(MultiplayerChat chat, out bool state)
    {
        ChatPanel panel = _instance;
        state = panel?.Active == true && chat && Event.current != null;
        if (!state)
        {
            return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name is not ("MainMenu" or "Updater");
        }

        if (panel._inputChat != chat.Pointer)
        {
            panel._inputChat = chat.Pointer;
            panel._drawTyping = chat.IsTyping;
            panel._hasPendingTyping = false;
            panel._drawNative = false;
        }

        if (Event.current.type == EventType.Layout)
        {
            if (panel._hasPendingTyping)
            {
                chat.IsTyping = panel._pendingTyping;
                panel._hasPendingTyping = false;
            }

            panel._drawTyping = chat.IsTyping;
            panel._drawNative = !panel.Hidden();
        }
        else
        {
            chat.IsTyping = panel._drawTyping;
        }

        return panel._drawNative;
    }

    internal static void AfterNativeGui(MultiplayerChat chat, bool state)
    {
        if (!state || !chat)
        {
            return;
        }

        ChatPanel panel = _instance;
        if (chat.IsTyping != panel._drawTyping)
        {
            panel._pendingTyping = chat.IsTyping;
            panel._hasPendingTyping = true;
        }

        chat.IsTyping = panel._drawTyping;
    }

    internal void Update()
    {
        string room = Active ? _session.Relay.CurrentRoom.Id : null;
        Log.EnsureRoom(_session.Relay ? _session.Relay.CurrentRoom?.Id : null);
        RoomChanged(room);

        _images.Update();
        for (int index = _uiMessages.Count - 1; index >= 0; index--)
        {
            var item = _uiMessages[index];
            if (!item.View.Alive)
            {
                item.View.Dispose();
                _uiMessages.RemoveAt(index);
                continue;
            }

            item.View.Update(Line(item.Entry), Options.ShowImages ? item.Entry.Images : Array.Empty<string>(), _images);
        }

        _nameplates.Update(room != null
            && (Options.ShowAllNames || PhotoMode.OwnName || PhotoMode.Hidden && PhotoMode.KeepNames));
        if (Options.NativeStyle)
        {
            _history.Clear();
        }
        else if (Options.Lifetime > 0f)
        {
            _history.RemoveAll(entry => Time.unscaledTime - entry.At >= Options.Lifetime);
        }
    }

    private void RoomChanged(string room)
    {
        if (_room == room)
        {
            return;
        }

        foreach (var item in _uiMessages)
        {
            item.View.Dispose();
        }

        _uiMessages.Clear();
        _images.Dispose();
        _room = room;
        _history.Clear();
        _followNewest = true;
        _inputChat = IntPtr.Zero;
        _hasPendingTyping = false;
    }

    internal void Draw()
    {
        MultiplayerChat chat = MultiplayerChat.Current;
        if (!Active || Hidden())
        {
            return;
        }

        DrawNames();
        if (Options.NativeStyle || !chat || _history.Count == 0)
        {
            return;
        }

        ChatOptions options = Options;
        float scale = OFCAPKHLKGB.POGNJBAHFPL(1f);
        bool typing = GUI.GetNameOfFocusedControl() == "ChatField";
        PrepareStyle(chat, options, scale);

        float width = Screen.width * options.Width;
        float left = 5f * scale;
        float bottom = Screen.height - 115f * scale;

        if (typing)
        {
            DrawHistory(options, left, bottom, width);
        }
        else
        {
            DrawRecent(options, left, bottom, width);
        }
    }

    internal void DrawNames()
    {
        if (!Active || Hidden())
        {
            return;
        }

        bool others = Options.ShowAllNames || PhotoMode.Hidden && PhotoMode.KeepNames;
        if (others || PhotoMode.OwnName)
        {
            _nameplates.Draw(MultiplayerChat.Current?.NameStyle, others);
        }
    }

    private void DrawRecent(ChatOptions options, float left, float bottom, float width)
    {
        float now = Time.unscaledTime;
        List<(Entry Entry, float Alpha)> lines = new();

        for (int index = _history.Count - 1; index >= 0 && lines.Count < options.Lines; index--)
        {
            Entry entry = _history[index];
            float age = now - entry.At;
            if (options.Lifetime > 0f && age >= options.Lifetime)
            {
                break;
            }

            float alpha = options.Lifetime > 0f ? Mathf.Clamp01(options.Lifetime - age) : 1f;
            lines.Add((entry, alpha));
        }

        Color previous = GUI.color;
        float view = Mathf.Min(bottom, Screen.height * 0.45f);
        GUI.BeginGroup(new Rect(left, bottom - view, width, view));
        float y = view;

        foreach (var (entry, alpha) in lines)
        {
            string line = Line(entry);
            string[] images = options.ShowImages ? entry.Images : Array.Empty<string>();
            float height = Height(line, width, images.Length);
            if (y <= 0f)
            {
                break;
            }

            float shown = Mathf.Min(y, height);
            y -= shown;
            GUI.BeginGroup(new Rect(0f, y, width, shown));
            DrawMessage(new Rect(0f, 0f, width, height), line, options.Background, alpha, images);
            GUI.EndGroup();
            y -= Gap;
        }

        GUI.EndGroup();
        GUI.color = previous;
    }

    private float ImageHeight => Mathf.Clamp(_style.lineHeight * 5f, 80f, 180f);

    private float TextHeight(string line, float width)
    {
        float available = Mathf.Max(1f, width - Padding * 2f);
        float height = _style.CalcHeight(new GUIContent(line), available);
        if (!_style.font)
        {
            return Mathf.Ceil(height);
        }

        TextGenerationSettings settings = new()
        {
            font = _style.font,
            fontSize = _style.fontSize,
            fontStyle = _style.fontStyle,
            color = Color.white,
            richText = true,
            lineSpacing = 1f,
            scaleFactor = 1f,
            textAnchor = TextAnchor.UpperLeft,
            horizontalOverflow = HorizontalWrapMode.Wrap,
            verticalOverflow = VerticalWrapMode.Overflow,
            generationExtents = new Vector2(available, 0f),
            pivot = new Vector2(0f, 1f),
            generateOutOfBounds = true
        };
        return Mathf.Ceil(Mathf.Max(height, _measure.GetPreferredHeight(line, settings)));
    }

    private float Height(string line, float width, int images = 0) => TextHeight(line, width) + Padding +
        images * (ImageHeight + Gap);

    private void DrawMessage(Rect box, string line, float background, float alpha, string[] images)
    {
        GUI.color = new Color(0f, 0f, 0f, background * alpha);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        float textHeight = Height(line, box.width);
        GUI.Label(
            new Rect(box.x + Padding, box.y + Padding * 0.5f, box.width - Padding * 2f, textHeight - Padding),
            line,
            _style);
        float top = box.y + textHeight;

        foreach (string url in images)
        {
            Rect preview = new(box.x + Padding, top, box.width - Padding * 2f, ImageHeight);
            Texture2D texture = _images.Get(url);
            if (texture)
            {
                GUI.DrawTexture(preview, texture, ScaleMode.ScaleToFit, true);
            }
            else
            {
                GUI.Label(preview, _images.ErrorFor(new[] { url }) == null
                    ? "Loading image..."
                    : "Image unavailable", _style);
            }

            top += ImageHeight + Gap;
        }
    }

    private void DrawHistory(ChatOptions options, float left, float bottom, float width)
    {
        float inner = width - 20f;
        string[] lines = _history.Select(Line).ToArray();
        float[] heights = lines.Select((
            line,
            index) => Height(line, inner, options.ShowImages ? _history[index].Images.Length : 0)).ToArray();
        float total = heights.Sum() + Gap * (lines.Length + 1);
        float view = Mathf.Min(total, Screen.height * 0.45f);
        float limit = Mathf.Max(0f, total - view);
        Rect area = new(left, bottom - view, width, view);

        Event current = Event.current;
        if (_wheelFrame != Time.frameCount)
        {
            _wheelFrame = Time.frameCount;
            float wheel = Input.mouseScrollDelta.y;

            if (wheel != 0f)
            {
                _scroll.y -= wheel * _style.lineHeight * 3f;
                _followNewest = false;
            }
        }

        if (current.type == EventType.ScrollWheel)
        {
            current.Use();
        }
        else if (current.type == EventType.KeyDown && current.keyCode is KeyCode.PageUp or KeyCode.PageDown)
        {
            _scroll.y += (current.keyCode == KeyCode.PageUp ? -1f : 1f) * view * 0.8f;
            _followNewest = false;
            current.Use();
        }

        _scroll.y = _followNewest ? limit : Mathf.Clamp(_scroll.y, 0f, limit);

        Color previous = GUI.color;
        _scroll = GUI.BeginScrollView(
            area,
            _scroll,
            new Rect(0f, 0f, width - 16f, total),
            GUIStyle.none,
            GUI.skin.verticalScrollbar);
        float y = Gap;

        for (int index = 0; index < lines.Length; index++)
        {
            if (y + heights[index] >= _scroll.y && y <= _scroll.y + view)
            {
                DrawMessage(new Rect(0f, y, inner, heights[index]), lines[index], options.Background, 1f,
                    options.ShowImages ? _history[index].Images : Array.Empty<string>());
            }

            y += heights[index] + Gap;
        }

        GUI.EndScrollView();
        GUI.color = previous;
        _followNewest = _scroll.y >= limit - 2f;
    }

    private bool Hidden()
    {
        RoomMultiplayerMenu menu = RoomMultiplayerMenu.Current;
        if (!menu || menu.IsPaused)
        {
            return true;
        }

        if (_menuFrame != Time.frameCount)
        {
            _menuFrame = Time.frameCount;
            _menuOpen = GameObject.FindWithTag("Menu");
        }

        return _menuOpen;
    }

    private static string Line(Entry entry)
    {
        ChatOptions options = Options;
        string message = options.ShowImages
            ? ChatMedia.WithoutImages(entry.Message, entry.Images.Where(_instance._images.Ready)) : entry.Message;
        string line = ChatRolePlay.Line(PlayerProfiles.LiveChatName(entry.Name),
            options.TextColor == "#FFFFFF"
                ? PlayerProfiles.ChatColor(entry.Name)
                : options.TextColor, message, options.AllowRichText);
        if (options.Bold)
        {
            line = "<b>" + line + "</b>";
        }

        if (options.Italic)
        {
            line = "<i>" + line + "</i>";
        }

        return line;
    }

    private void PrepareStyle(MultiplayerChat chat, ChatOptions options, float scale)
    {
        GUIStyle source = chat.NameStyle ?? GUI.skin.label;
        _style ??= new GUIStyle(source) { richText = true, wordWrap = true, alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip };
        _style.padding = new RectOffset();
        _style.margin = new RectOffset();
        _style.contentOffset = Vector2.zero;
        _style.fixedHeight = _style.fixedWidth = 0f;
        _style.font = source.font;
        _style.fontSize = Mathf.Max(10, Mathf.RoundToInt((source.fontSize > 0
            ? source.fontSize
            : 18f * scale) * options.TextSize));
        _style.normal.textColor = Color.white;
    }

    public void Dispose()
    {
        RoomChanged(null);
        _images.Dispose();
        Log.Dispose();
    }

    internal static PlayerNameVisibility Visibility(PlayerNetworkController player)
    {
        if (!_instance.Active || !player)
        {
            return PlayerNameVisibility.Native;
        }

        if (!player.NetworkObject || !player.IsClientInitialized)
        {
            return PlayerNameVisibility.Hidden;
        }

        if (player.IsOwner)
        {
            return PlayerNameVisibility.Native;
        }

        string mode = RoomMultiplayerMenu.Current?.GameMode;
        if (string.IsNullOrEmpty(mode))
        {
            mode = RoomProperties.Current?.GameMode;
        }

        return NameVisibility.Evaluate(mode, PlayerInfo.Local?.Team, player.Team,
            _instance._session.IsNullFrame && Options.ShowAllNames);
    }

    internal static void BeforeDrawName(DrawPlayerName label)
    {
        _nativeLabel = null;
        if (!_instance.Active || !Options.ShowAllNames || !label.Player || label.Player.IsOwner)
        {
            return;
        }

        _nativeLabel = label;
        _nativeEnemy = label.EnemyMarker;
        label.EnemyMarker = false;
    }

    internal static bool BeforeNameLabel(string text)
    {
        if (!_nativeLabel || !_nativeLabel.Player)
        {
            return true;
        }

        if (text == _nativeLabel.DisplayName)
        {
            return false;
        }

        return !_instance._profiles.TryGet(_nativeLabel.Player.OwnerId, out var profile) || text != profile.RichName;
    }

    internal static void AfterDrawName()
    {
        if (_nativeLabel)
        {
            _nativeLabel.EnemyMarker = _nativeEnemy;
        }

        _nativeLabel = null;
    }
}
