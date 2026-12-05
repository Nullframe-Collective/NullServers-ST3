using System.Security.Cryptography;

namespace NullServers.Network;

internal enum MusicAction
{
    PlayFile,
    PlayUrl,
    Pause,
    Resume,
    Stop,
    Seek,
    Volume,
    Loop
}

internal sealed record MusicCommand(MusicAction Action, string Source = "", float Value = 0f)
{
    internal bool Valid => Enum.IsDefined(typeof(MusicAction), Action) && Source is { Length: <= 1024 } &&
        float.IsFinite(Value) && Value is >= 0f and <= 7200f;
}

internal sealed record MusicState(string Revision, string Hash, string Name, int Bytes, double StartedAt,
    double Position = 0d, bool Paused = false, float Volume = 0.7f, bool Loop = false, string Url = null)
{
    internal bool Valid => (Url == null || Url.Length <= 1024 && Uri.TryCreate(Url, UriKind.Absolute, out var link) &&
        link.Scheme is "http" or "https") &&
        Revision is { Length: 32 } && Revision.All(Uri.IsHexDigit) && Hash is { Length: 64 } &&
        Hash.All(Uri.IsHexDigit) && Name is { Length: <= 96 } && Bytes is >= 12 and <= AudioFile.Limit &&
        double.IsFinite(StartedAt) && StartedAt >= 0d && double.IsFinite(Position) && Position is >= 0d and <= 7200d &&
        float.IsFinite(Volume) && Volume is >= 0f and <= 1f;

    internal double At(double now) => Math.Max(0d, Position + (Paused ? 0d : now - StartedAt));
}

internal static class AudioFile
{
    internal const int Limit = 16 * 1024 * 1024;

    internal static string Extension(byte[] bytes) => bytes is { Length: >= 12 and <= Limit }
        ? DetectExtension(bytes)
        : null;

    internal static string DetectExtension(ReadOnlySpan<byte> header)
    {
        if (header.Length < 12)
        {
            return null;
        }

        if (header[..4].SequenceEqual("RIFF"u8) && header.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            return ".wav";
        }

        if (header[..4].SequenceEqual("OggS"u8))
        {
            return ".ogg";
        }

        if (header[..3].SequenceEqual("ID3"u8) || header[0] == 255 && (header[1] & 224) == 224)
        {
            return ".mp3";
        }

        return null;
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
