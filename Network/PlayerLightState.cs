using NullServers.Room;

namespace NullServers.Network;

internal sealed record PlayerLightBeam(
    Rotation4 Rotation,
    Point3 Offset,
    int Shape,
    string Color,
    float Intensity,
    float Range,
    float Angle,
    float InnerAngle = 0f)
{
    internal bool Valid => Rotation != null
        && Offset != null
        && PlayerLightState.ValidBeam(Rotation, Offset, Shape, Color, Intensity, Range, Angle, InnerAngle);
}

internal sealed record PlayerLightState(int Tool = 0, bool Enabled = false, Rotation4 Rotation = null, Point3 Offset = null,
    int Shape = 1, string Color = "#FFFFFF", float Intensity = 1f, float Range = 20f, float Angle = 50f, PlayerLightBeam Fill = null, float InnerAngle = 0f)
{
    internal const int Flashlight = 1;
    internal const int ClassicFlashlight = 2;
    internal const int Torch = 3;
    internal const int WeaponAttachment = 5;
    internal const float MaxIntensity = 4f;
    internal const float MaxRange = 80f;

    internal bool Valid => Tool is >= 0 and <= WeaponAttachment && ValidBeam(
        Rotation,
        Offset,
        Shape,
        Color,
        Intensity,
        Range,
        Angle,
        InnerAngle) &&
        (!Enabled || Tool > 0 && Rotation != null && Offset != null) && (Fill == null || Fill.Valid);

    internal static bool ValidBeam(
        Rotation4 rotation,
        Point3 offset,
        int shape,
        string color,
        float intensity,
        float range,
        float angle,
        float innerAngle) =>
        shape is 0 or 1 && RoomOptions.IsValidColor(color) && float.IsFinite(intensity) && intensity is >= 0f and <= MaxIntensity &&
        float.IsFinite(range) && range is >= 0.1f and <= MaxRange && float.IsFinite(angle) && angle is >= 10f and <= 100f &&
        float.IsFinite(innerAngle) && innerAngle >= 0f && innerAngle <= angle && (rotation == null
            || rotation.Valid) && (offset == null || offset.Valid(12f) &&
            offset.X * offset.X + offset.Y * offset.Y + offset.Z * offset.Z <= 144f);
}
