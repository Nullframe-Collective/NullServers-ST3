using System.Text.Json;
using Il2Cpp;
using Il2CppFishNet.Connection;
using MelonLoader;
using MelonLoader.Utils;
using NullServers.Additional;
using NullServers.Content;
using NullServers.Game;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed class RoomMusic
{
    private sealed class Transfer(NetworkConnection connection)
    {
        internal readonly NetworkConnection Connection = connection;
        internal readonly TrafficBudget Budget = new(65536, 16384);
        internal int Offset;
    }

    private readonly SandboxWorld _world;
    private readonly Dictionary<int, Transfer> _sending = new();
    private readonly HashSet<int> _ready = new();
    private bool _autoStart;
    private bool _announced;
    private readonly Dictionary<IntPtr, (AudioSource Source, bool Muted)> _muted = new();
    private byte[] _file;
    private MusicDownload _receiving;
    private string _hash;
    private string _wanted;
    private string _failedHash;
    private float _requestAt;
    private float _muteAt;
    private float _loadedAt;
    private Task<(byte[] File, string Name, string Url)> _download;
    private CancellationTokenSource _cancel;
    private Task<byte[]> _direct;
    private CancellationTokenSource _directCancel;
    private string _directRevision;
    private AudioSource _source;
    private AudioClip _clip;
    private MusicDecoder _decode;
    private string _cache;

    internal MusicState State { get; private set; }
    internal string Status { get; private set; }
    internal float Duration => _clip ? _clip.length : 0f;
    internal float ListeningVolume { get; set; } = 1f;
    internal static string DirectoryPath => ContentFolders.PathFor(MelonEnvironment.UserDataDirectory, "Music");

    private static string ReceivedPath => Path.Combine(DirectoryPath, "Received");

    internal static double Clock => NetBootstrap.Current?.Network?.TimeManager is { } time
        ? time.Tick * time.TickDelta : Time.unscaledTimeAsDouble;

    internal RoomMusic(SandboxWorld world)
    {
        _world = world;
        Directory.CreateDirectory(DirectoryPath);
    }

    internal IEnumerable<string> Files => Directory.GetFiles(DirectoryPath).Where(path =>
        new[] { ".wav", ".mp3", ".ogg" }.Contains(Path.GetExtension(path).ToLowerInvariant())).Select(Path.GetFileName);

    internal void Submit(MusicAction action, string source = "", float value = 0f) =>
        _world.Submit(_world.Message(SandboxKind.Music) with
        {
            Data = JsonSerializer.Serialize(new MusicCommand(action, source, value))
        });

    internal string Request(int sender, string json)
    {
        if (!_world.Administrator(sender))
        {
            return "Only the host and trusted administrators can control music.";
        }

        MusicCommand command = JsonPacket.Read<MusicCommand>(json, 2048);
        if (command?.Valid != true)
        {
            return "Invalid music command.";
        }

        if (command.Action is MusicAction.PlayFile or MusicAction.PlayUrl)
        {
            _cancel?.Cancel();
            _cancel?.Dispose();
            _cancel = new();

            CancellationToken cancellation = _cancel.Token;
            if (command.Action == MusicAction.PlayUrl)
            {
                if (!Uri.TryCreate(command.Source, UriKind.Absolute, out var uri) || !PublicImage.Allowed(uri))
                {
                    return "Use a direct public WAV, MP3 or OGG URL.";
                }

                string name = Path.GetFileName(uri.AbsolutePath);
                string url = uri.AbsoluteUri;
                _download = Task.Run(
                    async () => (await PublicImage.DownloadFile(
                        url,
                        AudioFile.Limit,
                        cancellation).ConfigureAwait(false), name, url),
                    cancellation);
            }
            else
            {
                if (command.Source.Length == 0 || Path.GetFileName(command.Source) != command.Source ||
                    command.Source.IndexOfAny(new[] { '/', (char)92, ':' }) >= 0)
                {
                    return "Choose a filename from the host's Music folder.";
                }

                string path = Path.Combine(DirectoryPath, command.Source);
                if (!File.Exists(path) || new FileInfo(path).Length > AudioFile.Limit)
                {
                    return "Audio file missing or larger than 16 MB.";
                }

                string name = command.Source;
                _download = Task.Run(() => (File.ReadAllBytes(path), name, (string)null), cancellation);
            }

            _download.ContinueWith(task =>
            {
                _ = task.Exception;
            }, TaskContinuationOptions.OnlyOnFaulted);
            Status = "Loading audio on host...";
            return null;
        }

        if (command.Action == MusicAction.Stop)
        {
            _autoStart = false;
            _cancel?.Cancel();
            _download = null;
            Apply(null);
            Publish();
            return null;
        }

        if (State == null)
        {
            return "Choose a track first.";
        }

        if (command.Action is MusicAction.Pause or MusicAction.Resume)
        {
            _autoStart = false;
        }

        double position = Math.Min(7200d, State.At(Clock));
        State = command.Action switch
        {
            MusicAction.Pause => State with { Position = position, StartedAt = Clock, Paused = true },
            MusicAction.Resume => State with { Position = position, StartedAt = Clock, Paused = false },
            MusicAction.Seek => State with { Position = command.Value, StartedAt = Clock },
            MusicAction.Volume when command.Value <= 1f => State with { Volume = command.Value },
            MusicAction.Loop => State with { Loop = !State.Loop },
            _ => State
        };
        Publish();
        return null;
    }

    private void Publish()
        => _world.Send(_world.Message(SandboxKind.Music) with { Data = JsonSerializer.Serialize(State) });

    internal void Snapshot(NetworkConnection connection) => _world.Queue(_world.Message(SandboxKind.Music) with
    {
        Data = JsonSerializer.Serialize(State)
    }, connection);

    internal void Apply(MusicState state)
    {
        if (state != null && !state.Valid)
        {
            return;
        }

        bool different = state?.Hash != State?.Hash;
        bool revisionChanged = state?.Revision != State?.Revision;

        if (revisionChanged)
        {
            _announced = false;
            _ready.Clear();
        }

        if (state?.Revision != State?.Revision)
        {
            _failedHash = null;
        }

        State = state;
        if (different)
        {
            ReleaseClip();
            _receiving = null;
            _wanted = null;
            _sending.Clear();
            StopDirect();

            if (!_world.IsHost && state != null && Kept(state.Hash) is { } kept)
            {
                _file = kept;
                _hash = state.Hash;
            }
            else if (!_world.IsHost
                && state?.Url != null
                && Uri.TryCreate(state.Url, UriKind.Absolute, out var link)
                && PublicImage.Allowed(link))
            {
                _directCancel = new();
                _directRevision = state.Revision;
                _direct = PublicImage.DownloadFile(state.Url, AudioFile.Limit, _directCancel.Token);
                _direct.ContinueWith(task =>
                {
                    _ = task.Exception;
                }, TaskContinuationOptions.OnlyOnFaulted);
            }
        }

        if (state == null)
        {
            RestoreNative();
            Status = "Stopped.";
        }
    }

    internal void Receive(SandboxMessage message)
    {
        if (message.Kind == SandboxKind.Music)
        {
            MusicState state = JsonPacket.Read<MusicState>(message.Data, 8192);
            if (message.Data == "null" || state?.Valid == true)
            {
                Apply(state);
            }

            return;
        }

        if (State == null || message.Epoch != _world.Epoch || _receiving == null)
        {
            return;
        }

        MusicChunkResult result = _receiving.Append(message.Sequence, message.Id, message.Data);
        if (result == MusicChunkResult.Rejected)
        {
            return;
        }

        _requestAt = Time.unscaledTime + 15f;
        if (result == MusicChunkResult.Invalid)
        {
            Status = "Audio hash or format validation failed.";
            _receiving = null;
            _failedHash = State.Hash;
            return;
        }

        if (result != MusicChunkResult.Complete)
        {
            return;
        }

        _file = _receiving.Bytes;
        _hash = State.Hash;
        _receiving = null;
        Keep(_file, _hash);
    }

    private void StopDirect()
    {
        _directCancel?.Cancel();
        _directCancel?.Dispose();
        _directCancel = null;
        _direct = null;
    }

    private void FinishDirect()
    {
        byte[] file = _direct.IsCompletedSuccessfully ? _direct.Result : null;
        bool current = _directRevision == State.Revision;
        StopDirect();

        if (current && file != null && AudioFile.Hash(file) == State.Hash && AudioFile.Extension(file) != null)
        {
            _file = file;
            _hash = State.Hash;
            Keep(file, _hash);
        }
    }

    private static void Keep(byte[] file, string hash)
    {
        try
        {
            Directory.CreateDirectory(ReceivedPath);
            File.WriteAllBytes(Path.Combine(ReceivedPath, hash + ".audio"), file);

            foreach (FileInfo old in new DirectoryInfo(ReceivedPath).GetFiles("*.audio")
                .OrderByDescending(item => item.LastWriteTimeUtc)
                .Skip(30))
            {
                old.Delete();
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static byte[] Kept(string hash)
    {
        try
        {
            string path = Path.Combine(ReceivedPath, hash + ".audio");
            if (!File.Exists(path) || new FileInfo(path).Length > AudioFile.Limit)
            {
                return null;
            }

            byte[] file = File.ReadAllBytes(path);
            if (AudioFile.Hash(file) != hash || AudioFile.Extension(file) == null)
            {
                return null;
            }

            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return file;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal void SendFile(NetworkConnection connection, string revision, bool ready = false)
    {
        if (State == null || revision != State.Revision || _file == null || _hash != State.Hash)
        {
            return;
        }

        if (ready)
        {
            _ready.Add(connection.ClientId);
            return;
        }

        if (!_sending.ContainsKey(connection.ClientId))
        {
            _sending[connection.ClientId] = new Transfer(connection);
        }
    }

    internal void Update()
    {
        if (_world.IsHost && _download?.IsCompleted == true)
        {
            try
            {
                (byte[] file, string name, string url) = _download.GetAwaiter().GetResult();
                if (AudioFile.Extension(file) == null)
                {
                    throw new InvalidDataException("Use WAV, MP3 or OGG audio up to 16 MB.");
                }

                string hash = AudioFile.Hash(file);
                name = string.IsNullOrWhiteSpace(name) ? "Custom audio" : name.Trim();
                Apply(new MusicState(
                    Guid.NewGuid().ToString("N"),
                    hash,
                    name[..Math.Min(96, name.Length)],
                    file.Length,
                    Clock,
                    Paused: true,
                    Url: url));
                _autoStart = true;
                _loadedAt = Time.unscaledTime;
                _file = file;
                _hash = hash;
                Publish();
            }
            catch (Exception exception)
            {
                Status = "Cannot load audio: " + exception.Message;
            }

            _download = null;
        }

        if (State == null)
        {
            return;
        }

        if (_world.IsHost)
        {
            foreach (Transfer transfer in _sending.Values.ToArray())
            {
                if (!transfer.Connection.IsValid || !transfer.Connection.IsAuthenticated)
                {
                    _sending.Remove(transfer.Connection.ClientId);
                    continue;
                }

                for (int i = 0; i < 2 && transfer.Offset < _file.Length; i++)
                {
                    int count = Math.Min(MusicDownload.ChunkBytes, _file.Length - transfer.Offset);
                    if (!transfer.Budget.Spend(count + 600, Time.unscaledTime))
                    {
                        break;
                    }

                    _world.Send(_world.Message(SandboxKind.MusicChunk) with
                    {
                        Id = _file.Length,
                        Sequence = transfer.Offset,
                        Data = State.Revision + ":" + Convert.ToBase64String(_file, transfer.Offset, count)
                    }, transfer.Connection);
                    transfer.Offset += count;
                }

                if (transfer.Offset == _file.Length)
                {
                    _sending.Remove(transfer.Connection.ClientId);
                }
            }
        }
        else if (_direct != null)
        {
            if (_direct.IsCompleted)
            {
                FinishDirect();
            }
        }
        else if (_hash != State.Hash
            && _failedHash != State.Hash
            && (_wanted != State.Revision || Time.unscaledTime >= _requestAt))
        {
            _wanted = State.Revision;
            _receiving = new MusicDownload(State);
            _requestAt = Time.unscaledTime + 15f;
            _world.Submit(_world.Message(SandboxKind.MusicRequest) with
            {
                Data = State.Revision
            });
        }

        if (_hash == State.Hash && _failedHash != State.Hash && !_clip && _decode == null)
        {
            try
            {
                Decode();
            }
            catch (Exception exception)
            {
                Status = "Audio playback failed: " + exception.Message;
                _failedHash = State.Hash;
                ReleaseClip();
            }
        }

        if (_decode?.Ready == true)
        {
            try
            {
                _clip = _decode.Finish();
                if (!_clip || !float.IsFinite(_clip.length) || _clip.length <= 0f || _clip.length > 7200f)
                {
                    throw new InvalidDataException("Track exceeds two hours or cannot be decoded.");
                }

                GameObject root = new("NullFrameRoomMusic");
                _source = root.AddComponent<AudioSource>();
                _source.spatialBlend = 0f;
                _source.clip = _clip;
            }
            catch (Exception exception)
            {
                Status = "Audio playback failed: " + exception.Message;
                _failedHash = State.Hash;
            }

            _decode.Dispose();
            _decode = null;

            if (File.Exists(_cache))
            {
                File.Delete(_cache);
            }
        }

        if (!_source || !_clip)
        {
            return;
        }

        if (_world.Active && !_world.IsHost && !_announced)
        {
            _announced = true;
            _world.Submit(_world.Message(SandboxKind.MusicRequest) with
            {
                Data = State.Revision,
                Sequence = 1
            });
        }

        float wait = State.Url != null ? 20f : 90f;
        if (_world.IsHost
            && _autoStart
            && (_world.Listeners.All(_ready.Contains) || Time.unscaledTime - _loadedAt >= wait))
        {
            _autoStart = false;
            State = State with
            {
                StartedAt = Clock + 0.5d,
                Paused = false
            };
            Publish();
        }

        AudioRouting.Music(_source);
        _source.volume = State.Volume * ListeningVolume;
        _source.loop = State.Loop;
        double expected = State.At(Clock);
        float position = (float)(State.Loop ? expected % _clip.length : Math.Min(expected, _clip.length - 0.01f));

        if (Math.Abs(_source.time - position) > 0.25f)
        {
            _source.time = position;
        }

        if (State.Paused || Clock < State.StartedAt || !State.Loop && expected >= _clip.length)
        {
            _source.Pause();
        }
        else if (!_source.isPlaying)
        {
            _source.Play();
        }

        bool finished = !State.Loop && expected >= _clip.length;
        string playback = (_autoStart, State.Paused, finished) switch
        {
            (true, _, _) => " | buffering ("
                + _world.Listeners.Count(_ready.Contains)
                + "/"
                + _world.Listeners.Count()
                + "); Resume can start now",
            (_, true, _) => " | paused",
            (_, _, true) => " | finished",
            _ => " | playing"
        };
        Status = State.Name + playback;
        MuteNative();
    }

    private void Decode()
    {
        string extension = AudioFile.Extension(_file);
        _cache = Path.Combine(Path.GetTempPath(), "NullFrameMusic-" + Guid.NewGuid().ToString("N") + extension);
        File.WriteAllBytes(_cache, _file);
        AudioType type = extension switch
        {
            ".wav" => AudioType.WAV,
            ".ogg" => AudioType.OGGVORBIS,
            _ => AudioType.MPEG
        };
        _decode = new MusicDecoder(_cache, type);
    }

    private void MuteNative()
    {
        if (Time.unscaledTime < _muteAt)
        {
            return;
        }

        _muteAt = Time.unscaledTime + 1f;

        foreach (AudioSource source in UnityEngine.Object.FindObjectsOfType<AudioSource>())
        {
            if (source == _source || source.spatialBlend > 0f ||
                !(source.GetComponent<RoomMultiplayerMenu>() || source.outputAudioMixerGroup &&
                source.outputAudioMixerGroup.name.Equals("Music", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (!_muted.ContainsKey(source.Pointer))
            {
                _muted[source.Pointer] = (source, source.mute);
            }

            source.mute = true;
        }
    }

    private void RestoreNative()
    {
        foreach (var item in _muted.Values)
        {
            if (item.Source)
            {
                item.Source.mute = item.Muted;
            }
        }

        _muted.Clear();
    }

    private void ReleaseClip()
    {
        _decode?.Dispose();
        _decode = null;

        if (_source)
        {
            UnityEngine.Object.Destroy(_source.gameObject);
        }

        if (_clip)
        {
            UnityEngine.Object.Destroy(_clip);
        }

        _source = null;
        _clip = null;

        if (_cache != null && File.Exists(_cache))
        {
            File.Delete(_cache);
        }
    }

    internal void Clear()
    {
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
        _download = null;
        StopDirect();
        Apply(null);
        ReleaseClip();
        _sending.Clear();
        _file = null;
        _receiving = null;
        _hash = _wanted = _failedHash = null;
        _ready.Clear();
        _autoStart = _announced = false;
    }
}
