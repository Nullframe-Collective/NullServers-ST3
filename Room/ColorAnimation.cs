namespace NullServers.Room;

internal static class ColorAnimation
{
    internal static (float R, float G, float B) Sample(int mode, string first, string second, float speed, double time)
    {
        static (float R, float G, float B) Read(string hex) =>
            (Convert.ToInt32(hex.Substring(1, 2), 16) / 255f, Convert.ToInt32(hex.Substring(3, 2), 16) / 255f,
                Convert.ToInt32(hex.Substring(5, 2), 16) / 255f);

        var a = Read(first);
        if (mode == 0 || speed == 0f)
        {
            return a;
        }

        double cycle = time * speed;

        if (mode == 2)
        {
            var b = Read(second);
            float blend = (float)(0.5 - Math.Cos(cycle * Math.PI * 2d) * 0.5);
            return (a.R + (b.R - a.R) * blend, a.G + (b.G - a.G) * blend, a.B + (b.B - a.B) * blend);
        }

        float hue = (float)(cycle - Math.Floor(cycle)) * 6f;
        float x = 1f - Math.Abs(hue % 2f - 1f);
        return (int)hue switch
        {
            0 => (1f, x, 0f),
            1 => (x, 1f, 0f),
            2 => (0f, 1f, x),
            3 => (0f, x, 1f),
            4 => (x, 0f, 1f),
            _ => (1f, 0f, x)
        };
    }
}
