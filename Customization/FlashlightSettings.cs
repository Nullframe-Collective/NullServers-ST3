using NullServers.Network;
using NullServers.Room;

namespace NullServers.Customization;

internal sealed record FlashlightSettings(
    bool Enabled = false,
    string Color = "#FFFFFF",
    float Intensity = 1f,
    float Range = 20f)
{
    internal const float MinIntensity = 0.1f;
    internal const float MaxIntensity = PlayerLightState.MaxIntensity;
    internal const float MinRange = 5f;
    internal const float MaxRange = 60f;

    internal FlashlightSettings Normalize() => this with
    {
        Color = RoomOptions.IsValidColor(Color) ? Color.ToUpperInvariant() : "#FFFFFF",
        Intensity = float.IsFinite(Intensity) ? Math.Clamp(Intensity, MinIntensity, MaxIntensity) : 1f,
        Range = float.IsFinite(Range) ? Math.Clamp(Range, MinRange, MaxRange) : 20f
    };
}
