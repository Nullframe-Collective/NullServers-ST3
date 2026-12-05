using Il2Cpp;
using NullServers.Additional;
using NullServers.Network;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NullServers.UI;

internal sealed class ClientShortcuts
{
    private readonly RelaySession _session;
    private readonly ServerMenu _menu;
    private GUIStyle _style;
    private Font _font;
    private float _fontAt;
    private bool _showInfo;
    private bool _drawInfo;
    private float _sampleTime;
    private int _frames;
    private string _metrics = "";

    internal ClientShortcuts(RelaySession session, ServerMenu menu)
    {
        _session = session;
        _menu = menu;
    }

    internal void Update()
    {
        bool returnKey = Input.GetKeyDown(ClientPreferences.ReturnKey);
        bool infoKey = Input.GetKeyDown(ClientPreferences.ShowInfoKey);
        if ((returnKey || infoKey) && !Sandbox.SandboxWorld.Typing())
        {
            if (returnKey)
            {
                _menu.ReturnToMainMenu();
                return;
            }

            _showInfo = !_showInfo;
            ResetSample();
        }

        if (!_showInfo)
        {
            _drawInfo = false;
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        _drawInfo = scene.IsValid() && scene.name is not ("MainMenu" or "Updater");
        if (!_drawInfo)
        {
            ResetSample();
            return;
        }

        _frames++;
        _sampleTime += Time.unscaledDeltaTime;
        if (_sampleTime < 0.25f && _metrics.Length != 0)
        {
            return;
        }

        if (_sampleTime <= 0f)
        {
            return;
        }

        int fps = Mathf.RoundToInt(_frames / _sampleTime);
        if (_sampleTime >= 0.25f)
        {
            _frames = 0;
            _sampleTime = 0f;
        }

        string color = fps switch
        {
            < 30 => "#FF6161",
            < 50 => "#FFD65E",
            _ => "#71E382"
        };
        var manager = NetBootstrap.Current ? NetBootstrap.Current.Network : null;
        string ping = manager && manager.ClientManager.Started && !(_session.Relay && _session.Relay.OfflineMode)
            ? manager.TimeManager.RoundTripTime + " ms"
            : "—";
        _metrics = $"FPS: <color={color}>{fps}</color>    PING: {ping}";
    }

    private void ResetSample()
    {
        _sampleTime = 0f;
        _frames = 0;
        _metrics = "";
    }

    internal void Draw()
    {
        if (!_drawInfo || Event.current?.type != EventType.Repaint)
        {
            return;
        }

        using MenuUi.State state = new(GUI.skin);
        GUIStyle style = PrepareStyle(GUI.skin.label);
        GUI.Label(new Rect(10f, 6f, 310f, style.fontSize + 10f), _metrics, style);
    }

    private GUIStyle PrepareStyle(GUIStyle source)
    {
        _style ??= MenuUi.TextStyle(source, richText: true);
        if (!_font && Time.unscaledTime >= _fontAt)
        {
            _fontAt = Time.unscaledTime + 1f;
            _font = GameUi.SlenderFont();
            if (_font)
            {
                _style.font = _font;
            }
        }

        _style.fontSize = Mathf.Clamp(Screen.height / 64, 13, 26);
        _style.normal.textColor = Color.white;
        return _style;
    }
}
