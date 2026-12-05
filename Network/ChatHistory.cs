using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NullServers.Network;

internal sealed class ChatHistory : IDisposable
{
    internal sealed record Entry(DateTimeOffset Time, string Name, string Message)
    {
        internal string Line => $"[{Time.ToLocalTime():HH:mm:ss}] {Name}: {Message}";
    }

    private static readonly Regex Tags = new(
        "</?(?:b|i|color|size)(?:\\s*=\\s*[^<>]{0,80})?\\s*>|<br\\s*/?>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(50));
    private readonly List<long> _offsets = new();
    private FileStream _stream;
    private string _path;
    private long _validLength;
    private bool _failed;

    internal string Room { get; private set; }
    internal string Error { get; private set; }
    internal int Count => _offsets.Count;

    internal void EnsureRoom(string room)
    {
        if (Room == room)
        {
            return;
        }

        Dispose();
        Room = room;
        Error = null;
        _failed = false;
    }

    internal static string Plain(string text, int maximum)
    {
        text ??= "";
        if (text.Length > maximum * 4)
        {
            text = text[..(maximum * 4)];
        }

        string value = Tags.Replace(text.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' '), match =>
            match.Value.StartsWith("<br", StringComparison.OrdinalIgnoreCase) ? " " : "");
        return new string(value.Where(character => !char.IsControl(character)).Take(maximum).ToArray());
    }

    internal void Add(DateTimeOffset time, string name, string message)
    {
        if (Room == null || _failed)
        {
            return;
        }

        try
        {
            if (_stream == null)
            {
                string folder = Path.Combine(Path.GetTempPath(), "NullServers", "Chat");
                Directory.CreateDirectory(folder);
                _path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                _stream = new FileStream(
                    _path,
                    FileMode.CreateNew,
                    FileAccess.ReadWrite,
                    FileShare.Read | FileShare.Delete,
                    4096,
                    FileOptions.DeleteOnClose);
            }

            Entry entry = new(time, Plain(name, 256), Plain(ChatRolePlay.Plain(message), 4096));
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry) + "\n");
            long offset = _stream.Seek(0, SeekOrigin.End);
            _stream.Write(bytes);
            _offsets.Add(offset);
            _validLength = offset + bytes.Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _failed = true;
            Error = "Cannot keep chat log: " + exception.Message;
        }
    }

    internal Entry[] Page(int first, int count = 100)
    {
        if (_stream == null || first < 0 || first >= Count || count < 1)
        {
            return Array.Empty<Entry>();
        }

        count = Math.Min(count, Count - first);
        List<Entry> entries = new(count);

        for (int i = first; i < first + count; i++)
        {
            long end = i + 1 < Count ? _offsets[i + 1] : _validLength;
            int length = checked((int)(end - _offsets[i]));
            byte[] bytes = new byte[length];
            _stream.Position = _offsets[i];
            int at = 0;

            while (at < length)
            {
                int read = _stream.Read(bytes, at, length - at);
                if (read == 0)
                {
                    throw new IOException("The chat log is incomplete.");
                }

                at += read;
            }

            Entry entry = JsonSerializer.Deserialize<Entry>(bytes);
            if (entry != null)
            {
                entries.Add(entry);
            }
        }

        return entries.ToArray();
    }

    internal Task<string> Save(string directory)
    {
        if (_stream == null || Count == 0)
        {
            return Task.FromException<string>(new InvalidOperationException("There are no messages to save."));
        }

        try
        {
            Directory.CreateDirectory(directory);
            _stream.Flush();
            FileStream source = new(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int count = Count;
            string output = Path.Combine(directory, "Chat-"
                + DateTimeOffset.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss")
                + "Z-"
                + Guid.NewGuid().ToString("N")[..6]
                + ".txt");
            return Task.Run(() =>
            {
                using (source)
                using (StreamReader reader = new(source, Encoding.UTF8))
                using (StreamWriter writer = new(
                    new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
                    new UTF8Encoding(true)))
                {
                    writer.WriteLine("NullServers chat log — messages received during this room session");
                    for (int i = 0; i < count; i++)
                    {
                        string line = reader.ReadLine();
                        if (line == null)
                        {
                            throw new IOException("The chat log is incomplete.");
                        }

                        Entry entry = JsonSerializer.Deserialize<Entry>(line);

                        if (entry != null)
                        {
                            writer.WriteLine(entry.Line);
                        }
                    }
                }

                return output;
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Task.FromException<string>(exception);
        }
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _stream = null;
        _path = null;
        _validLength = 0;
        _offsets.Clear();
        Room = null;
    }
}
