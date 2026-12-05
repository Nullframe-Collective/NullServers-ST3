using System.Globalization;
using System.Text;

namespace NullServers.Network;

internal static class ChatMarkup
{
    private static readonly HashSet<string> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        "black", "blue", "brown", "cyan", "darkblue", "green", "grey", "lightblue", "lime", "magenta", "maroon", "navy", "olive", "orange", "purple", "red", "silver", "teal", "white", "yellow"
    };

    internal static string Format(string text)
    {
        text ??= "";
        StringBuilder result = new(text.Length + 32);
        Stack<string> tags = new();

        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] != '<')
            {
                result.Append(text[index]);
                continue;
            }

            int end = text.IndexOf('>', index + 1);
            string tag = end > index && end - index <= 80 ? text[(index + 1)..end].Trim().ToLowerInvariant() : "";
            string kind = tag is "b" or "i" ? tag : null;
            int equals = tag.IndexOf('=');

            if (equals > 0)
            {
                string name = tag[..equals].Trim();
                string value = tag[(equals + 1)..].Trim().Trim('"', '\'');
                if (name == "color" && ValidColor(value))
                {
                    kind = "color";
                    tag = "color=" + value;
                }
                else if (name == "size"
                    && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int size)
                    && size > 0)
                {
                    kind = "size";
                    tag = "size=" + Math.Clamp(size, 1, 96).ToString(CultureInfo.InvariantCulture);
                }
            }

            if (tag is "br" or "br/" or "br /")
            {
                result.Append('\n');
                index = end;
            }
            else if (kind != null && tags.Count < 16)
            {
                tags.Push(kind);
                result.Append('<').Append(tag).Append('>');
                index = end;
            }
            else if (tag.StartsWith('/') && tags.Count > 0 && tag[1..] == tags.Peek())
            {
                tags.Pop();
                result.Append('<').Append(tag).Append('>');
                index = end;
            }
            else
            {
                result.Append("<\u200B");
            }
        }

        while (tags.Count > 0)
        {
            result.Append("</").Append(tags.Pop()).Append('>');
        }

        return result.ToString();
    }

    private static bool ValidColor(string value) => Colors.Contains(value) ||
        value.Length is 7 or 9 && value[0] == '#' && value[1..].All(Uri.IsHexDigit);
}
