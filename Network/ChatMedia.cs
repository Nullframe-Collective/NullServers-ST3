using System.Net;
using System.Text.RegularExpressions;
using NullServers.Additional;

namespace NullServers.Network;

internal static class ChatMedia
{
    internal const int Maximum = 2;

    private static readonly Regex Links = new("https?://[^\\s<>\\[\\]\\\"']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(50));

    internal static string WithoutImages(string message, IEnumerable<string> loaded)
    {
        if (string.IsNullOrEmpty(message))
        {
            return message ?? "";
        }

        HashSet<string> images = new(loaded, StringComparer.Ordinal);
        if (images.Count == 0)
        {
            return message;
        }

        return Links.Replace(message, match =>
        {
            string link = ImageLink(match.Value);
            return images.Contains(link) ? match.Value[link.Length..] : match.Value;
        }).Trim();
    }

    private static string ImageLink(string value) => value.TrimEnd('.', ',', ';', '!', '?', ')', '}', ':');

    internal static string[] Images(string message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return Array.Empty<string>();
        }

        List<string> result = new();
        foreach (Match match in Links.Matches(message.Length > 4096 ? message[..4096] : message))
        {
            string link = ImageLink(match.Value);
            if (link.Length > 1024 || result.Contains(link, StringComparer.Ordinal) || !Uri.TryCreate(
                link,
                UriKind.Absolute,
                out var uri) ||
                !PublicImage.Allowed(uri) || IPAddress.TryParse(uri.DnsSafeHost, out var address)
                    && !PublicImage.IsPublic(address))
            {
                continue;
            }

            string extension = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
            if (extension is not (".png" or ".jpg" or ".jpeg" or ".gif"))
            {
                continue;
            }

            result.Add(link);
            if (result.Count == Maximum)
            {
                break;
            }
        }

        return result.ToArray();
    }
}
