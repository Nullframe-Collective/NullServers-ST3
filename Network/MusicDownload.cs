namespace NullServers.Network;

internal enum MusicChunkResult
{
    Rejected,
    Pending,
    Complete,
    Invalid
}

internal sealed class MusicDownload
{
    internal const int ChunkBytes = 4096;

    private readonly MusicState _state;

    internal byte[] Bytes { get; }
    internal int Received { get; private set; }

    internal MusicDownload(MusicState state)
    {
        if (state?.Valid != true)
        {
            throw new ArgumentException("Invalid audio transfer.", nameof(state));
        }

        _state = state;
        Bytes = new byte[state.Bytes];
    }

    internal MusicChunkResult Append(int offset, int total, string data)
    {
        if (offset != Received || total != Bytes.Length || data is not { Length: > 33 and <= 33 + (ChunkBytes + 2) / 3 * 4 } ||
            !data.StartsWith(_state.Revision + ":", StringComparison.Ordinal))
        {
            return MusicChunkResult.Rejected;
        }

        byte[] chunk;
        try
        {
            chunk = Convert.FromBase64String(data.Substring(33));
        }
        catch (FormatException)
        {
            return MusicChunkResult.Rejected;
        }

        if (chunk.Length is < 1 or > ChunkBytes || chunk.Length > Bytes.Length - Received)
        {
            return MusicChunkResult.Rejected;
        }

        Buffer.BlockCopy(chunk, 0, Bytes, Received, chunk.Length);
        Received += chunk.Length;
        if (Received != Bytes.Length)
        {
            return MusicChunkResult.Pending;
        }

        return AudioFile.Hash(Bytes) == _state.Hash && AudioFile.Extension(Bytes) != null
            ? MusicChunkResult.Complete : MusicChunkResult.Invalid;
    }
}
