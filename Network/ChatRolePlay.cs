namespace NullServers.Network;

internal static class ChatRolePlay
{
    private const char Marker = '⁣';
    internal const int RollLimit = 1000000;

    internal enum Kind
    {
        Say,
        Me,
        Do,
        Success,
        Failure,
        Roll,
        OutOfCharacter
    }

    internal static string Strip(string message) => message?.Replace(Marker.ToString(), "") ?? "";

    internal static string Command(string message, bool enabled, Func<int, int> random)
    {
        string original = Strip(message);
        string text = original.TrimStart();
        if (!enabled || !text.StartsWith("/", StringComparison.Ordinal))
        {
            return original;
        }

        if (text.StartsWith("//", StringComparison.Ordinal))
        {
            return Argument(text[2..]) is { } ooc ? Mark("ooc", ooc) : original;
        }

        int space = text.IndexOf(' ');
        string command = (space < 0 ? text[1..] : text[1..space]).ToLowerInvariant();
        string argument = space < 0 ? null : Argument(text[(space + 1)..]);

        switch (command)
        {
            case "me" when argument != null:
                return Mark("me", argument);
            case "do" when argument != null:
                return Mark("do", argument);
            case "try" when argument != null:
                return Mark(random(2) == 0 ? "try+" : "try-", argument);
            case "b" when argument != null:
                return Mark("ooc", argument);
            case "roll":
                int maximum = argument != null
                    && int.TryParse(argument, out int value) ? Math.Clamp(value, 2, RollLimit) : 100;
                return Mark("roll", (random(maximum) + 1) + "/" + maximum);
            default:
                return original;
        }
    }

    internal static (Kind Kind, string Text) Parse(string message)
    {
        if (message == null || message.Length < 3 || message[0] != Marker)
        {
            return (Kind.Say, message ?? "");
        }

        int end = message.IndexOf(Marker, 1);
        if (end < 0)
        {
            return (Kind.Say, message);
        }

        string text = message[(end + 1)..];
        Kind kind = message[1..end] switch
        {
            "me" => Kind.Me,
            "do" => Kind.Do,
            "try+" => Kind.Success,
            "try-" => Kind.Failure,
            "roll" => Kind.Roll,
            "ooc" => Kind.OutOfCharacter,
            _ => Kind.Say
        };

        return kind == Kind.Say ? (Kind.Say, Strip(message)) : (kind, text);
    }

    internal static string Line(string name, string color, string message, bool richText = false)
    {
        (Kind kind, string text) = Parse(message);
        string escaped = richText ? ChatMarkup.Format(text) : Escape(text);

        return kind switch
        {
            Kind.Me => $"<color=#C2A2DA>* {name}<color=#C2A2DA> {escaped}</color></color>",
            Kind.Do => $"<color=#C2A2DA>* {escaped} (( {name}<color=#C2A2DA> ))</color></color>",
            Kind.Success => $"<color=#C2A2DA>* {name}<color=#C2A2DA> tried to {escaped}</color></color> <color=#55DD55>— success</color>",
            Kind.Failure => $"<color=#C2A2DA>* {name}<color=#C2A2DA> tried to {escaped}</color></color> <color=#FF5555>— failed</color>",
            Kind.Roll => $"<color=#C2A2DA>* {name}<color=#C2A2DA> rolled {RollText(escaped)}</color></color>",
            Kind.OutOfCharacter => $"<color=#9A9A9A>(( {name}<color=#9A9A9A>: {escaped} ))</color></color>",
            _ => $"{name}<color=#A0A0A0>:</color>  <color={color}>{escaped.TrimStart()}</color>"
        };
    }

    internal static string Plain(string message)
    {
        (Kind kind, string text) = Parse(message);
        return kind switch
        {
            Kind.Me or Kind.Do => "* " + text,
            Kind.Success => "* tried to " + text + " — success",
            Kind.Failure => "* tried to " + text + " — failed",
            Kind.Roll => "* rolled " + RollText(text),
            Kind.OutOfCharacter => "(( " + text + " ))",
            _ => text
        };
    }

    private static string RollText(string text)
    {
        string[] parts = text.Split('/');
        return parts.Length == 2 ? parts[0] + " (1-" + parts[1] + ")" : text;
    }

    internal static string Escape(string text) => (text ?? "").Replace("<", "<​");

    private static string Argument(string text)
    {
        string value = text.Trim();
        return value.Length == 0 ? null : value;
    }

    private static string Mark(string kind, string text) => Marker + kind + Marker + text;
}
