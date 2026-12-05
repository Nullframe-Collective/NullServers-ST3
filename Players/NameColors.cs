using System.Text;

namespace NullServers.Players;

internal enum NameColorMode
{
    Static,
    Rgb,
    Gradient,
    Pulse,
    Blink,
    Rainbow,
    Shine
}

internal static class NameColors
{
    internal static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    private static bool PerLetter(NameColorMode mode) => mode is NameColorMode.Gradient
        or NameColorMode.Rainbow
        or NameColorMode.Shine;

    internal static string Color(PlayerProfile profile, double time, double offset = 0)
    {
        double phase = Phase(profile, time) + offset;

        return profile.ColorMode switch
        {
            NameColorMode.Rgb or NameColorMode.Rainbow => Hue(phase),
            NameColorMode.Gradient => Blend(Palette(profile), phase),
            NameColorMode.Pulse => Brightness(
                Parse(profile.ColorHex),
                0.25 + 0.75 * (Math.Sin(phase * Math.PI * 2) + 1) * 0.5),
            NameColorMode.Blink => phase - Math.Floor(phase) < 0.5 ? profile.ColorHex : profile.GradientColor,
            _ => profile.ColorHex
        };
    }

    internal static string RichName(PlayerProfile profile, double time, string displayName = null)
    {
        string name = displayName ?? profile.Nickname;
        if (!PerLetter(profile.ColorMode))
        {
            return $"<color={Color(profile, time)}>{name}</color>";
        }

        Rune[] letters = name.EnumerateRunes().ToArray();
        if (letters.Length == 0)
        {
            return "";
        }

        StringBuilder result = new();
        for (int index = 0; index < letters.Length; index++)
        {
            double offset = index / (double)letters.Length;
            string color = profile.ColorMode == NameColorMode.Shine
                ? Shine(profile, time, offset)
                : Color(profile, time, offset);
            result.Append("<color=").Append(color).Append('>').Append(letters[index]).Append("</color>");
        }

        return result.ToString();
    }

    private static double Phase(
        PlayerProfile profile,
        double time) => time * profile.ColorSpeed * 0.2 * (profile.Reverse ? -1 : 1);

    private static int[] Palette(PlayerProfile profile) =>
        new[] { profile.ColorHex, profile.GradientColor }.Concat(profile.ExtraColors ?? Array.Empty<string>())
            .Select(Parse)
            .ToArray();

    private static string Blend(int[] colors, double phase)
    {
        if (colors.Length == 2)
        {
            return Mix(colors[0], colors[1], (Math.Sin(phase * Math.PI * 2) + 1) * 0.5);
        }

        double position = (phase - Math.Floor(phase)) * colors.Length;
        int first = (int)position % colors.Length;
        return Mix(colors[first], colors[(first + 1) % colors.Length], position - Math.Floor(position));
    }

    private static string Shine(PlayerProfile profile, double time, double offset)
    {
        double sweep = Phase(profile, time);
        double distance = Math.Abs(offset - (sweep - Math.Floor(sweep)));
        distance = Math.Min(distance, 1 - distance);
        double light = Math.Clamp(1 - distance * 6, 0, 1);
        return Mix(Parse(profile.ColorHex), 0xFFFFFF, light * 0.85);
    }

    private static string Hue(double phase)
    {
        double hue = (phase - Math.Floor(phase)) * 6;
        int sector = (int)hue;
        int rising = (int)Math.Round((hue - sector) * 255);
        int falling = 255 - rising;
        return sector switch
        {
            0 => $"#FF{rising:X2}00",
            1 => $"#{falling:X2}FF00",
            2 => $"#00FF{rising:X2}",
            3 => $"#00{falling:X2}FF",
            4 => $"#{rising:X2}00FF",
            _ => $"#FF00{falling:X2}"
        };
    }

    private static int Parse(string hex) => Convert.ToInt32(hex[1..], 16);

    private static string Mix(int first, int second, double amount)
    {
        int Channel(int shift) => (int)Math.Round(((first >> shift) & 255) * (1 - amount) + ((second >> shift) & 255) * amount);

        return $"#{Channel(16):X2}{Channel(8):X2}{Channel(0):X2}";
    }

    private static string Brightness(int color, double amount)
    {
        int Channel(int shift) => (int)Math.Round(((color >> shift) & 255) * amount);

        return $"#{Channel(16):X2}{Channel(8):X2}{Channel(0):X2}";
    }
}
