using System.Net;
using System.Text;

namespace NullServers.Additional;

internal static class CommunityText
{
    internal const string BlacklistUrl = "https://raw.githubusercontent.com/Nullframe-Collective/Nullframe-Content/refs/heads/main/Blacklist.txt";
    internal const string UpdatesUrl = "https://pastebin.com/raw/Ph2u8AG8";
    internal const string VersionUrl = "https://raw.githubusercontent.com/Nullframe-Collective/Nullframe-Content/refs/heads/main/NullServersVersion";
    internal const string CreditsUrl = "https://raw.githubusercontent.com/Nullframe-Collective/Nullframe-Content/refs/heads/main/NullCredits.txt";

    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    internal static async Task<string> Download(string url, CancellationToken cancellation)
    {
        if (url != BlacklistUrl && url != UpdatesUrl && url != VersionUrl && url != CreditsUrl)
        {
            throw new ArgumentException("Unknown community document.", nameof(url));
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.CacheControl = new()
        {
            NoCache = true
        };
        using HttpResponseMessage response = await Client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token).ConfigureAwait(false);
        int limit = url == BlacklistUrl ? 262144 : url == VersionUrl ? 256 : url == CreditsUrl ? 16384 : 65536;
        return await Read(response, limit, timeout.Token).ConfigureAwait(false);
    }

    internal static bool IsOutdated(string current, string latest)
    {
        string line = latest?.Split('\n')[0].Trim();
        return Version.TryParse(current, out Version installed) &&
            Version.TryParse(line, out Version published) &&
            Normalize(installed) < Normalize(published);
    }

    private static Version Normalize(Version version) =>
        new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));

    internal static async Task<string> Read(HttpResponseMessage response, int limit, CancellationToken cancellation)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException("Community document returned HTTP " + (int)response.StatusCode + ".");
        }

        if (!string.Equals(
            response.Content.Headers.ContentType?.MediaType,
            "text/plain",
            StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("The community document must be plain text.");
        }

        if (response.Content.Headers.ContentLength > limit)
        {
            throw new IOException("The community document is too large.");
        }

        using Stream source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        using MemoryStream output = new();
        byte[] buffer = new byte[4096];
        int count;

        while ((count = await source.ReadAsync(buffer.AsMemory(), cancellation).ConfigureAwait(false)) > 0)
        {
            if (output.Length + count > limit)
            {
                throw new IOException("The community document is too large.");
            }

            output.Write(buffer, 0, count);
        }

        string text = new UTF8Encoding(false, true).GetString(output.ToArray());
        if (text.Any(character => char.IsControl(character) && character is not '\n' and not '\r' and not '\t'))
        {
            throw new IOException("The community document contains invalid text.");
        }

        return CommunityDocument.Normalize(text);
    }
}
