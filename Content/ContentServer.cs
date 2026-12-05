using System.Text;
using Il2CppFishNet.Connection;
using NullServers.Additional;
using NullServers.Network;
using NullServers.Players;
using NullServers.Server;
using UnityEngine;

namespace NullServers.Content;

internal sealed class ContentServer
{
    private sealed class Range
    {
        internal string Path;
        internal string Pack;
        internal string Hash;
        internal string File;
        internal long Offset;
        internal long FileLength;
        internal long Sent;
        internal int Length;
        internal DateTime Written;

        internal Task<byte[]> Data;
        internal int Header = -1;
    }

    private sealed class Peer
    {
        internal IntPtr Connection;
        internal bool CatalogPending;
        internal float CatalogAt;
        internal readonly TrafficBudget Budget = new(256 * 1024, 32 * 1024);
        internal readonly Queue<Range> Ranges = new();
    }

    private sealed class CatalogJob
    {
        internal int Client;
        internal IntPtr Connection;
        internal string Room;
        internal string Pack;
        internal string Hash;
        internal ContentSource[] Sources;
        internal Task<ContentFile[]> Work;
    }

    private const int MaxQueuedRanges = 8;
    private const int MaxQueuedCatalogs = 8;

    private readonly RelaySession _session;
    private readonly ServerControl _control;
    private readonly PlayerProfiles _profiles;
    private readonly Dictionary<int, Peer> _peers = new();
    private readonly ContentCatalog _catalog = new();
    private readonly Queue<CatalogJob> _catalogQueue = new();
    private readonly List<CatalogJob> _catalogJobs = new();
    private TrafficBudget _total = NewTotalBudget();
    private string _room;

    internal ContentServer(RelaySession session, ServerControl control, PlayerProfiles profiles)
    {
        _session = session;
        _control = control;
        _profiles = profiles;
        profiles.ContentReceived += Receive;
    }

    internal void Update()
    {
        string room = _control.CanManage ? _control.Room.Id : null;
        if (room != _room)
        {
            _room = room;
            _peers.Clear();
            _catalogQueue.Clear();
            _total = NewTotalBudget();
        }

        UpdateCatalogs();
        if (room == null)
        {
            return;
        }

        float now = Time.unscaledTime;
        foreach (var pair in _peers.ToArray())
        {
            if (!_control.Manager.ServerManager.Clients.TryGetValue(pair.Key, out var connection)
                || connection.Pointer != pair.Value.Connection)
            {
                _peers.Remove(pair.Key);
                continue;
            }

            Serve(connection, pair.Value, now);
        }
    }

    private static TrafficBudget NewTotalBudget() => new(512 * 1024, 64 * 1024);

    private void Serve(NetworkConnection connection, Peer peer, float now)
    {
        while (peer.Ranges.TryPeek(out Range range))
        {
            if (!range.Data.IsCompleted)
            {
                return;
            }

            byte[] data = range.Data.IsCompletedSuccessfully ? range.Data.Result : null;
            if (data == null)
            {
                peer.Ranges.Clear();
                Send(connection, Failed(range.Pack, range.Hash, range.Data.IsCompletedSuccessfully
                    ? "The host's pack changed during the download."
                    : "The host could not read its pack."));
                return;
            }

            if (range.Header < 0)
            {
                ContentMessage sample = Message(ContentStage.Chunk, range.Pack, range.Hash) with
                {
                    File = range.File,
                    Offset = range.Offset + range.Length,
                    Data = ""
                };
                range.Header = Encoding.UTF8.GetByteCount(sample.Serialize());
            }

            int fits = Math.Min(ContentMessage.ChunkSize, (_profiles.PacketRoom - range.Header) / 4 * 3);
            if (fits <= 0)
            {
                peer.Ranges.Clear();
                Send(
                    connection,
                    Failed(range.Pack, range.Hash, "The host's network packets are too small for downloads."));
                return;
            }

            int size = (int)Math.Min(fits, range.Length - range.Sent);
            int cost = range.Header + (size + 2) / 3 * 4;
            if (!peer.Budget.CanSpend(cost, now) || !_total.CanSpend(cost, now))
            {
                return;
            }

            peer.Budget.Spend(cost, now);
            _total.Spend(cost, now);
            Send(connection, Message(ContentStage.Chunk, range.Pack, range.Hash) with
            {
                File = range.File,
                Offset = range.Offset + range.Sent,
                Data = Convert.ToBase64String(data, (int)range.Sent, size)
            });

            range.Sent += size;
            if (range.Sent >= range.Length)
            {
                peer.Ranges.Dequeue();
            }
        }
    }

    private static byte[] ReadRange(string path, long offset, int length, long fileLength, DateTime written)
    {
        FileInfo info = new(path);
        if (!info.Exists
            || info.Length != fileLength
            || info.LastWriteTimeUtc != written
            || (info.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            return null;
        }

        byte[] data = new byte[length];
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        stream.Position = offset;
        int read = 0;
        while (read < length)
        {
            int count = stream.Read(data, read, length - read);
            if (count == 0)
            {
                throw new IOException("Unexpected end of file.");
            }

            read += count;
        }

        return data;
    }

    private void Receive(NetworkConnection connection, ContentMessage message)
    {
        if (!_control.CanManage || message.Room != _room || !connection.IsValid || !connection.IsAuthenticated ||
            !_control.Manager.ServerManager.Clients.TryGetValue(
                connection.ClientId,
                out var current) || current.Pointer != connection.Pointer)
        {
            return;
        }

        if (!_peers.TryGetValue(connection.ClientId, out var peer) || peer.Connection != connection.Pointer)
        {
            _peers[connection.ClientId] = peer = new Peer { Connection = connection.Pointer };
        }

        _control.Compatibility?.KeepAlive(connection.ClientId);

        if (!TryFindPack(message.Pack, message.Hash, out PackKind kind, out string directory, out PropPackSource prop))
        {
            Send(connection, Failed(message.Pack, message.Hash, "The host does not offer this pack."));
            return;
        }

        if (message.Stage == ContentStage.ListFiles)
        {
            if (peer.CatalogPending || Time.unscaledTime < peer.CatalogAt || _catalogQueue.Count >= MaxQueuedCatalogs)
            {
                return;
            }

            peer.CatalogAt = Time.unscaledTime + 0.25f;
            ContentSource[] sources = PackFiles.Allowed(kind).Select(name =>
                new ContentSource(
                    name,
                    prop?.File(name) ?? Path.Combine(directory, name),
                    PackFiles.Limit(kind, name))).ToArray();
            peer.CatalogPending = true;
            _catalogQueue.Enqueue(new CatalogJob
            {
                Client = connection.ClientId,
                Connection = connection.Pointer,
                Room = _room,
                Pack = message.Pack,
                Hash = message.Hash,
                Sources = sources
            });
        }
        else if (message.Stage == ContentStage.Range)
        {
            Enqueue(connection, peer, kind, directory, prop, message);
        }
    }

    private void Enqueue(
        NetworkConnection connection,
        Peer peer,
        PackKind kind,
        string directory,
        PropPackSource prop,
        ContentMessage message)
    {
        if (!PackFiles.Allowed(kind).Contains(message.File) || peer.Ranges.Count >= MaxQueuedRanges)
        {
            return;
        }

        string path = prop?.File(message.File) ?? Path.Combine(directory, message.File);
        FileInfo info = new(path);

        if (!info.Exists
            || (info.Attributes & FileAttributes.ReparsePoint) != 0
            || message.Offset > info.Length - message.Length
            || info.Length > PackFiles.Limit(kind, message.File))
        {
            Send(connection, Failed(message.Pack, message.Hash, "Invalid file range."));
            return;
        }

        long offset = message.Offset;
        int length = message.Length;
        long fileLength = info.Length;
        DateTime written = info.LastWriteTimeUtc;
        peer.Ranges.Enqueue(new Range
        {
            Path = path,
            Pack = message.Pack,
            Hash = message.Hash,
            File = message.File,
            Offset = offset,
            Length = length,
            FileLength = fileLength,
            Written = written,
            Data = Task.Run(() => ReadRange(path, offset, length, fileLength, written)),
        });
    }

    private bool CatalogPeer(CatalogJob job, out NetworkConnection connection)
    {
        connection = null;
        return _control.CanManage && job.Room == _room &&
            _peers.TryGetValue(job.Client, out var peer) && peer.Connection == job.Connection &&
            _control.Manager.ServerManager.Clients.TryGetValue(job.Client, out connection) &&
            connection.Pointer == job.Connection && connection.IsValid && connection.IsAuthenticated;
    }

    private void UpdateCatalogs()
    {
        foreach (CatalogJob job in _catalogJobs.ToArray())
        {
            if (!job.Work.IsCompleted)
            {
                continue;
            }

            _catalogJobs.Remove(job);
            ContentFile[] files = null;
            try
            {
                files = job.Work.GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                MelonLoader.MelonLogger.Warning("Content catalog read failed: " + exception.Message);
            }

            if (!CatalogPeer(job, out var connection))
            {
                continue;
            }

            _peers[job.Client].CatalogPending = false;
            Send(connection, files == null ? Failed(job.Pack, job.Hash, "The host could not read its pack.") :
                Message(ContentStage.Files, job.Pack, job.Hash) with
                {
                    Files = files
                });
        }

        while (_catalogJobs.Count < 2 && _catalogQueue.TryDequeue(out var next))
        {
            if (!CatalogPeer(next, out _))
            {
                continue;
            }

            ContentSource[] sources = next.Sources;
            next.Work = Task.Run(() => _catalog.Read(sources));
            _catalogJobs.Add(next);
        }
    }

    private bool TryFindPack(string id, string hash, out PackKind kind, out string directory, out PropPackSource prop)
    {
        kind = default;
        directory = null;
        FrameworkManifest offered = _session.Content;
        prop = null;
        if (_session.IsNullFrame && offered.PropAssets.Any(asset => asset.Id == id && asset.Hash == hash))
        {
            kind = PackKind.Prop;
            prop = _session.Props?.FindPropPack(id);
            return prop?.Shareable == true;
        }

        foreach (var (assets, addon, packKind) in new[]
        {
            (offered.Weapons, Frameworks.Weapons, PackKind.Weapon),
            (offered.Customization, Frameworks.Customization, PackKind.Cosmetic),
            (offered.NPCAssets, Frameworks.NPCs, PackKind.NPC)
        })
        {
            if (addon == null || !assets.Any(asset => asset.Id == id && asset.Hash == hash))
            {
                continue;
            }

            object item = addon.Installed.FirstOrDefault(value => addon.Text(value, "Id") == id
                && addon.Text(value, "ContentHash") == hash);
            directory = item == null ? null : addon.Text(item, "Path");
            kind = packKind;
            return directory != null && Directory.Exists(directory);
        }

        return false;
    }

    private ContentMessage Message(ContentStage stage, string pack, string hash) => new(1, _room, stage, pack, hash);

    private ContentMessage Failed(
        string pack,
        string hash,
        string error) => Message(ContentStage.Failed, pack, hash) with { Error = error };

    private void Send(
        NetworkConnection connection,
        ContentMessage message) => _profiles.SendContent(message, connection);
}
