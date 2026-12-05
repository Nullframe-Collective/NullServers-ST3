using NullServers.Room;

namespace NullServers.Network;

internal sealed record PropLightSettings(int Mode = 0, string Color = "#FFFFFF", float Intensity = 1f, float Range = 10f,
    float Angle = 50f, Point3 Direction = null)
{
    internal const int RoomLimit = 64;
    internal const int PlayerLimit = 24;

    internal bool Valid => Mode is >= 0 and <= 2 && RoomOptions.IsValidColor(Color) &&
        float.IsFinite(Intensity) && Intensity is >= 0f and <= 1000f && float.IsFinite(Range) && Range is >= 0f and <= 1024f &&
        float.IsFinite(Angle) && Angle is >= 1f and <= 179f && (Direction == null || Direction.Valid());

    internal bool Enabled => Mode > 0 && Intensity > 0f && Range > 0f;
}
