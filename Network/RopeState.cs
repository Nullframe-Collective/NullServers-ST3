using NullServers.Room;

namespace NullServers.Network;

internal sealed record RopeState(int Id, int Owner, int First, int Second, Point3 FirstAnchor, Point3 SecondAnchor,
    float Length, float Width = 0.025f, string Color = "#B59D72", string MapPath = null)
{
    internal bool ToMap => !string.IsNullOrEmpty(MapPath);

    internal const int Limit = 512;
    internal const int PlayerLimit = 64;
    internal const float MinLength = 0.01f;
    internal const float MaxLength = 1024f;

    internal static bool ValidWidth(float value) => value is >= 0.001f and <= 10f;

    internal bool Valid => Id is >= 0 and < 1000000 && Owner >= 0 && First is > 0 and < 1000000 &&
        (ToMap ? Second == 0 && MapPath is { Length: > 0 and <= 256 } && MapPath.Split('/').Length == 3 &&
            MapPath.Split('/').All(part => int.TryParse(part, out int index)
                && index >= 0) : Second is > 0 and < 1000000 && First != Second) &&
        FirstAnchor?.Valid(100f) == true && SecondAnchor?.Valid(ToMap ? 50000f : 100f) == true &&
        float.IsFinite(Length) && Length is >= MinLength and <= MaxLength && ValidWidth(Width) && RoomOptions.IsValidColor(Color);
}
