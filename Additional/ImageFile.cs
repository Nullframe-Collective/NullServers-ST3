namespace NullServers.Additional;

internal sealed record ImageFile(byte[] Data, GifImage Gif = null)
{
    internal static async Task<ImageFile> Load(string url, CancellationToken cancellation)
    {
        byte[] bytes = await PublicImage.Download(url, cancellation).ConfigureAwait(false);
        if (!GifImage.IsGif(bytes))
        {
            return new ImageFile(bytes);
        }

        GifImage gif = await Task.Run(() => GifImage.Decode(bytes, cancellation), cancellation).ConfigureAwait(false);
        return new ImageFile(null, gif);
    }
}
