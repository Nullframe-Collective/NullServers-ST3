using System.Globalization;
using Il2Cpp;
using NullServers.Network;
using NullServers.Sandbox;
using UnityEngine;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private Text _musicStatus;
    private int _musicTab;
    private Slider _musicTimeline;
    private Text _musicTime;
    private Text _musicTitle;
    private float? _musicSeek;
    private float? _musicVolume;
    private float _musicSeekAt;
    private float _musicVolumeAt;
    private string _musicUrl = "";
    private string _musicFile = "";

    private static int MusicCategory(Volume volume) => volume?.Categories == null ? -1 :
        Enumerable.Range(0, volume.Categories.Count).FirstOrDefault(index => volume.Categories[index].isMusic, -1);

    private void MusicPage()
    {
        GameUi.Clear(_body);
        _musicStatus = _musicTime = _musicTitle = null;
        _musicTimeline = null;
        var tabs = _ui.Row(_body, 0f, 48f);

        for (int index = 0; index < 2; index++)
        {
            int selected = index;
            _ui.RowButton(tabs, index == 0 ? "Soundtracks" : "Custom player", () =>
            {
                _musicTab = selected;
                MusicPage();
            }, index * 0.5f, index * 0.5f + 0.49f);
        }

        _themeDirty = true;
        var content = _ui.Scroll(_body, "MusicPlayer", 60f).content;

        if (_musicTab == 0)
        {
            Soundtracks(content);
            return;
        }

        var state = _world.Music.State;
        _musicTitle = _ui.Label(
            _ui.Row(content, 0f, 52f),
            state?.Name ?? "No track selected",
            30,
            TextAnchor.MiddleCenter);
        _musicTitle.fontStyle = FontStyle.Bold;
        _musicStatus = _ui.Label(_ui.Row(content, 56f, 46f), "", 20, TextAnchor.MiddleCenter);
        _musicTime = _ui.Label(_ui.Row(content, 106f, 30f), "00:00 / 00:00", 20, TextAnchor.MiddleRight);
        _musicTimeline = _ui.Slider(_ui.Row(content, 144f, 22f), 0f, value =>
        {
            _musicSeek = value;
            _musicSeekAt = Time.unscaledTime + 0.4f;
        }, 0f, Mathf.Max(1f, _world.Music.Duration));
        _musicTimeline.interactable = _world.IsAdmin && state != null;
        var controls = _ui.Row(content, 184f, 52f);
        _ui.RowButton(
            controls,
            "|<",
            () => _world.Music.Submit(MusicAction.Seek, value: 0f),
            0f,
            0.16f).interactable = _world.IsAdmin;
        LiveButton(controls, () => _world.Music.State?.Paused == true ? ">  Resume" : "||  Pause",
            () => _world.Music.Submit(_world.Music.State?.Paused == true
                ? MusicAction.Resume
                : MusicAction.Pause), 0.18f, 0.52f).interactable = _world.IsAdmin;
        _ui.RowButton(
            controls,
            "Stop",
            () => _world.Music.Submit(MusicAction.Stop),
            0.54f,
            0.74f).interactable = _world.IsAdmin;
        LiveButton(controls, () => OnOff("Loop", _world.Music.State?.Loop == true),
            () => _world.Music.Submit(MusicAction.Loop), 0.76f, 1f).interactable = _world.IsAdmin;
        float y = 256f;
        _ui.Range(_ui.Row(content, y), "Room volume", state?.Volume ?? 0.7f, 0f, 1f, value =>
        {
            _musicVolume = value;
            _musicVolumeAt = Time.unscaledTime + 0.4f;
        }).interactable = _world.IsAdmin;
        y += 62f;
        _ui.Range(_ui.Row(content, y), "My listening volume", _world.Music.ListeningVolume, 0f, 1f,
            value => _world.Music.ListeningVolume = value);
        y += 62f;
        _ui.Label(_ui.Row(content, y, 48f), "Open audio · direct WAV / MP3 / OGG URL (up to 16 MB)", 22);
        y += 56f;
        var url = _ui.Input(_ui.Row(content, y), _musicUrl, "https://.../track.mp3", value => _musicUrl = value, 1024);
        y += 58f;
        _ui.RowButton(
            _ui.Row(content, y),
            ">  Play URL for everyone",
            () => _world.Music.Submit(MusicAction.PlayUrl, url.text.Trim())).interactable = _world.IsAdmin;
        y += 66f;
        _ui.Label(
            _ui.Row(content, y, 75f),
            "Host files: UserData/NullFrame/Content/Music. An administrator can enter a filename that exists on the host.",
            22);
        y += 80f;
        var file = _ui.Input(_ui.Row(content, y), _musicFile, "track.mp3", value => _musicFile = value, 100);
        y += 58f;
        _ui.RowButton(
            _ui.Row(content, y),
            "Play host file",
            () => _world.Music.Submit(MusicAction.PlayFile, file.text)).interactable = _world.IsAdmin;
        y += 58f;

        foreach (string name in _world.Music.Files.Take(100))
        {
            string selected = name;
            _ui.RowButton(
                _ui.Row(content, y),
                name,
                () => _world.Music.Submit(MusicAction.PlayFile, selected)).interactable = _world.IsAdmin;
            y += 56f;
        }

        _ui.Height(content, y + 10f);
    }

    private void UpdateMusicPlayer()
    {
        var state = _world.Music.State;
        if (_musicTitle)
        {
            _musicTitle.text = state?.Name ?? "No track selected";
        }

        float duration = _world.Music.Duration;
        float position = (float)(state?.At(RoomMusic.Clock) ?? 0d);

        if (duration > 0f)
        {
            position = state?.Loop == true ? position % duration : Mathf.Min(position, duration);
        }

        if (_musicTimeline)
        {
            _musicTimeline.maxValue = Mathf.Max(1f, duration);
            _musicTimeline.interactable = _world.IsAdmin && state != null && duration > 0f;

            if (!_musicSeek.HasValue)
            {
                _musicTimeline.SetValueWithoutNotify(position);
            }
        }

        if (_musicTime)
        {
            _musicTime.text = TrackTime(_musicSeek ?? position) + " / " + TrackTime(duration);
        }
    }

    private void ApplyPendingMusicControls()
    {
        if (!_world.Active || _world.Music.State == null)
        {
            _musicSeek = _musicVolume = null;
            return;
        }

        if (_musicSeek is { } seek && Time.unscaledTime >= _musicSeekAt)
        {
            _world.Music.Submit(MusicAction.Seek, value: seek);
            _musicSeek = null;
        }

        if (_musicVolume is { } volume && Time.unscaledTime >= _musicVolumeAt)
        {
            _world.Music.Submit(MusicAction.Volume, value: volume);
            _musicVolume = null;
        }
    }

    private static string TrackTime(float seconds) => ((int)seconds / 60).ToString("00")
        + ":"
        + ((int)seconds % 60).ToString("00");

    private void Soundtracks(RectTransform content)
    {
        int category = MusicCategory(_volume);
        if (category < 0)
        {
            return;
        }

        _ui.Label(
            _ui.Row(content, 0f, 70f),
            "Original game soundtracks. Only the host and trusted administrators can change the room's music.",
            22);
        var options = _volume.Categories[category].options;
        float y = 80f;

        for (int index = 0; options != null && index < options.Count; index++)
        {
            int selected = index;
            _ui.RowButton(_ui.Row(content, y), (string)options[index].optionName, () =>
                _world.Admin(
                    PlayerCommand.Option,
                    _world.LocalId,
                    category,
                    selected.ToString(CultureInfo.InvariantCulture)))
                .interactable = _world.IsAdmin;
            y += 56f;
        }

        _ui.Height(content, y + 10f);
    }
}
