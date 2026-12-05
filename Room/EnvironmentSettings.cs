namespace NullServers.Room;

internal sealed record RenderOptions(
    bool Fog,
    int FogMode,
    string FogColor,
    float FogDensity,
    float FogStart,
    float FogEnd,
    bool Skybox,
    string SkyboxName,
    float Exposure,
    string AmbientColor,
    float AmbientIntensity,
    float ReflectionIntensity,
    float SunIntensity,
    string SkyboxUrl = "",
    int SkyMode = 0,
    string SkyColor = "#3088CC",
    string SkyColor2 = "#101030",
    float SkySpeed = 0.1f,
    int FogAnimation = 0,
    string FogColor2 = "#FFFFFF",
    float FogSpeed = 0.1f,
    int AmbientAnimation = 0,
    string AmbientColor2 = "#FFFFFF",
    float AmbientSpeed = 0.1f,
    bool TileSkyImage = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool HideClouds = false)
{
    internal bool Valid =>
        SkyMode is >= 0 and <= 3 && FogAnimation is >= 0 and <= 2 && AmbientAnimation is >= 0 and <= 2 &&
        new[] { SkyColor, SkyColor2, FogColor2, AmbientColor2 }.All(RoomOptions.IsValidColor) &&
        new[] { SkySpeed, FogSpeed, AmbientSpeed }.All(value => float.IsFinite(value) && value is >= 0f and <= 5f) &&
        FogMode is >= 1 and <= 3 &&
        RoomOptions.IsValidColor(FogColor) &&
        RoomOptions.IsValidColor(AmbientColor) &&
        SkyboxName is { Length: <= 128 } &&
        Customization.Appearance.ValidUrl(SkyboxUrl) &&
        new[] { FogDensity, FogStart, FogEnd, Exposure, AmbientIntensity, ReflectionIntensity, SunIntensity }.All(float.IsFinite) &&
        FogDensity is >= 0f and <= 1f &&
        FogStart is >= 0f and <= 50000f &&
        FogEnd >= FogStart && FogEnd <= 50000f &&
        Exposure is >= 0f and <= 8f &&
        AmbientIntensity is >= 0f and <= 8f &&
        ReflectionIntensity is >= 0f and <= 2f &&
        SunIntensity is >= 0f and <= 8f;
}

internal sealed record MapPart(
    string Path,
    Network.Point3 Position,
    Network.Rotation4 Rotation,
    Network.Point3 Scale,
    string Color = "#FFFFFF",
    bool Visible = true,
    bool Solid = true)
{
    internal bool Valid => Path is { Length: > 0 and <= 256 } && Path.Split('/').All(part => int.TryParse(
        part,
        out int index)
        && index >= 0) &&
        Position?.Valid() == true && Rotation?.Valid == true && Scale?.Valid(100000f) == true &&
        Scale.X >= 0.05f && Scale.Y >= 0.05f && Scale.Z >= 0.05f && RoomOptions.IsValidColor(Color);
}

internal sealed record WorldSettings(
    Network.Point3 Scale,
    Network.Point3 Rotation,
    Network.Point3 Gravity,
    MapPart[] Parts = null)
{
    internal static readonly WorldSettings Default = new(new(1f, 1f, 1f), new(0f, 0f, 0f), new(0f, -9.81f, 0f));

    internal bool Valid => Scale?.Valid(10f) == true && Scale.X >= 0.1f && Scale.Y >= 0.1f && Scale.Z >= 0.1f &&
        Rotation?.Valid(360f) == true && Gravity?.Valid(100f) == true &&
        (Parts == null
            || Parts.Length <= 64
                && Parts.All(part => part?.Valid == true)
                && Parts.Select(part => part.Path).Distinct().Count() == Parts.Length);
}

internal sealed record ChatOptions(
    float Lifetime = 30f,
    int Lines = 8,
    float Width = 0.42f,
    float TextSize = 1f,
    float Background = 0.35f,
    bool RolePlay = false,
    bool ShowAllNames = false,
    bool NativeStyle = false,
    bool AllowRichText = true,
    string TextColor = "#FFFFFF",
    bool Bold = false,
    bool Italic = false,
    bool ShowImages = true)
{
    internal static readonly ChatOptions Default = new();
    internal const int History = 200;

    internal bool Valid =>
        RoomOptions.IsValidColor(TextColor) && float.IsFinite(Lifetime) && Lifetime is >= 0f and <= 600f && Lines is >= 1 and <= 20 &&
        float.IsFinite(Width) && Width is >= 0.2f and <= 0.9f && float.IsFinite(TextSize) && TextSize is >= 0.6f and <= 2f &&
        float.IsFinite(Background) && Background is >= 0f and <= 1f;
}

internal sealed record EnvironmentSettings(
    bool AllowFlight = false,
    RenderOptions Rendering = null,
    bool KeepRagdolls = false,
    bool ThrowAnyone = false,
    WorldSettings World = null,
    bool AllowProne = false,
    float FlightSpeed = 7f,
    bool FlightNoclip = true,
    ChatOptions Chat = null,
    bool SyncRagdolls = true,
    float VoiceDistance = 40f,
    bool VoiceEcho = false,
    float FootstepDistance = 20f,
    bool ShowPlayerLights = true)
{
    internal EnvironmentSettings Official() => this with
    {
        AllowFlight = false,
        FlightNoclip = false,
        AllowProne = false,
        ThrowAnyone = false,
        Rendering = null,
        World = null,
        KeepRagdolls = false,
        SyncRagdolls = false,
        Chat = Chat is { ShowAllNames: true } chat ? chat with
        {
            ShowAllNames = false
        } : Chat
    };

    internal const float MinFlightSpeed = 1f;
    internal const float MaxFlightSpeed = 60f;
    internal const float MinVoiceDistance = 2f;
    internal const float MaxVoiceDistance = 500f;

    internal bool Valid => (Rendering == null
        || Rendering.Valid) && (World == null || World.Valid) && (Chat == null || Chat.Valid) &&
        float.IsFinite(FlightSpeed) && FlightSpeed is >= MinFlightSpeed and <= MaxFlightSpeed &&
        float.IsFinite(VoiceDistance) && VoiceDistance is >= MinVoiceDistance and <= MaxVoiceDistance &&
        float.IsFinite(FootstepDistance) && FootstepDistance is >= 0f and <= 60f;
}
