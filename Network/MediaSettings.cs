namespace NullServers.Network;

internal enum MediaDevice
{
    None,
    Camera,
    Monitor
}

internal sealed record MediaSettings(int Source = 0, float Fov = 60f, float Range = 100f)
{
    internal bool Valid => Source is >= 0 and < 1000000 && float.IsFinite(Fov) && Fov is >= 1f and <= 179f &&
        float.IsFinite(Range) && Range is >= 0.1f and <= 2000f;

    internal static MediaDevice Kind(string asset) => asset switch
    {
        "kit:Camera" => MediaDevice.Camera,
        "kit:Monitor" => MediaDevice.Monitor,
        _ => MediaDevice.None
    };
}
