using MelonLoader.Utils;
using NullServers.Content;
using NullServers.Network;
using NullServers.Sandbox;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class MenuMusic : IDisposable
{
    private const long MaxFileSize = 64L * 1024 * 1024;
    private readonly string _file = ContentFolders.PathFor(MelonEnvironment.UserDataDirectory, "MenuMusic");
    private AudioSource _source;
    private AudioClip _clip;
    private AudioClip _original;
    private bool _originalLoop;
    private bool _originalPlaying;
    private MusicDecoder _decode;
    private string _staged;
    private MenuMediaDialog _dialog;

    internal void Bind(RectTransform options, GameUi ui, AudioSource source)
    {
        Dispose();
        _source = source;
        _dialog = new(
            options,
            ui,
            "Menu Music",
            "Choose an MP3, OGG or WAV from your computer.",
            "Choose Track",
            Choose,
            Reset);
        if (_source && File.Exists(_file))
        {
            Load(_file, false);
        }
    }

    internal void Open() => _dialog.Open();

    private void Choose()
    {
        if (_decode != null)
        {
            return;
        }

        try
        {
            string path = LocalFilePicker.Choose("Choose main menu music", "Audio files", "*.mp3;*.ogg;*.wav");
            if (path != null)
            {
                Load(path, true);
            }
        }
        catch (IOException exception)
        {
            _dialog.Status(exception.Message);
        }
    }

    private void Load(string path, bool save)
    {
        if (!_source)
        {
            _dialog.Status("The game's menu audio source is unavailable.");
            return;
        }

        try
        {
            using FileStream input = File.OpenRead(path);
            if (input.Length is < 12 or > MaxFileSize)
            {
                throw new InvalidDataException("Choose an audio file up to 64 MB.");
            }

            Span<byte> header = stackalloc byte[12];
            string extension = input.Read(header) == header.Length ? AudioFile.DetectExtension(header) : null;
            AudioType type = extension switch
            {
                ".wav" => AudioType.WAV,
                ".ogg" => AudioType.OGGVORBIS,
                ".mp3" => AudioType.MPEG,
                _ => throw new InvalidDataException("Choose an MP3, OGG or WAV file.")
            };

            if (save)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                _staged = _file + "." + Guid.NewGuid().ToString("N") + extension;
                using FileStream output = File.Open(_staged, FileMode.CreateNew, FileAccess.Write);
                input.Position = 0;
                input.CopyTo(output);
            }

            _decode = new MusicDecoder(_staged ?? path, type);
            _dialog.Status("Loading music...");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _dialog.Status("Could not load music. " + exception.GetBaseException().Message);
            ClearPending();
        }
    }

    internal void Update()
    {
        _dialog?.Update();
        if (!_source)
        {
            ClearPending();
            Restore();
            return;
        }

        if (_decode?.Ready == true)
        {
            CompleteLoad();
        }
    }

    private void CompleteLoad()
    {
        AudioClip clip = null;
        try
        {
            clip = _decode.Finish();
            if (!clip || !float.IsFinite(clip.length) || clip.length is <= 0f or > 7200f)
            {
                throw new InvalidDataException("The track could not be decoded or exceeds two hours.");
            }

            CloseDecoder();
            if (_staged != null)
            {
                File.Move(_staged, _file, true);
                _staged = null;
            }

            if (!_clip || _source.clip != _clip)
            {
                _original = _source.clip;
                _originalLoop = _source.loop;
                _originalPlaying = _source.isPlaying;
            }

            _source.Stop();
            _source.clip = clip;
            _source.loop = true;
            _source.Play();
            if (_clip)
            {
                Object.Destroy(_clip);
            }

            _clip = clip;
            clip = null;
            _dialog.Status("Custom menu music applied.");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _dialog.Status("Could not play music. " + exception.GetBaseException().Message);
        }
        finally
        {
            if (clip)
            {
                Object.Destroy(clip);
            }

            ClearPending();
        }
    }

    private void Reset()
    {
        try
        {
            File.Delete(_file);
            ClearPending();
            Restore();
            _dialog.Status("Default menu music restored.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _dialog.Status(exception.Message);
        }
    }

    private void Restore()
    {
        if (!_clip)
        {
            return;
        }

        if (_source && _source.clip == _clip)
        {
            _source.Stop();
            _source.clip = _original;
            _source.loop = _originalLoop;
            if (_original && _originalPlaying)
            {
                _source.Play();
            }
        }

        Object.Destroy(_clip);
        _clip = null;
        _original = null;
    }

    private void CloseDecoder()
    {
        _decode?.Dispose();
        _decode = null;
    }

    private void ClearPending()
    {
        CloseDecoder();
        if (_staged == null)
        {
            return;
        }

        try
        {
            File.Delete(_staged);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MelonLoader.MelonLogger.Warning("Could not remove temporary menu music. " + exception.Message);
        }
        finally
        {
            _staged = null;
        }
    }

    public void Dispose()
    {
        ClearPending();
        Restore();
        _dialog?.Dispose();
        _dialog = null;
        _source = null;
    }
}
