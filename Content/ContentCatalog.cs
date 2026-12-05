using System.Collections.Concurrent;

namespace NullServers.Content;

internal sealed record ContentSource(string Name, string Path, long Maximum);

internal sealed class ContentCatalog
{
    private readonly ConcurrentDictionary<string, (long Length, DateTime Written, string Sha256)> _hashes =
        new(StringComparer.OrdinalIgnoreCase);

    internal ContentFile[] Read(IEnumerable<ContentSource> sources)
    {
        List<ContentFile> files = new();
        foreach (ContentSource source in sources)
        {
            FileInfo info = new(source.Path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > source.Maximum)
            {
                continue;
            }

            long length = info.Length;
            DateTime written = info.LastWriteTimeUtc;

            if (!_hashes.TryGetValue(info.FullName, out var cached)
                || cached.Length != length
                || cached.Written != written)
            {
                cached = (length, written, PackFiles.Sha256(info.FullName));
                info.Refresh();
                if (!info.Exists || info.Length != length || info.LastWriteTimeUtc != written ||
                    (info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("The content file changed while hashing.");
                }

                _hashes[info.FullName] = cached;
            }

            files.Add(new ContentFile(source.Name, length, cached.Sha256));
        }

        return files.ToArray();
    }
}
