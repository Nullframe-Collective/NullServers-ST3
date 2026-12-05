using NullServers.Customization;

namespace NullServers.Network;

internal sealed record NpcState(int Id, float Scale = 1f, bool Frozen = false, int Team = -1, float Health = 0f,
    float Damage = -1f, float Speed = -1f, float AttackRange = -1f, float TurnSpeed = -1f,
    float Acceleration = -1f, float StoppingDistance = -1f, float Radius = -1f, string Texture = "")
{
    internal bool Valid => Texture is { Length: <= Appearance.UrlLimit } && Appearance.ValidUrl(Texture) && Id is >= -1 and < 2000000 && PlayerSettings.ValidScale(Scale) &&
        Team is >= -1 and <= 1 && float.IsFinite(Health) && Health >= 0f &&
        new[] { Damage, Speed, AttackRange, TurnSpeed, Acceleration, StoppingDistance, Radius }.All(float.IsFinite) &&
        (Damage == -1f || Damage is >= 0f and <= 1000000f) && (Speed == -1f || Speed is >= 0f and <= 1024f) &&
        (AttackRange == -1f
            || AttackRange is >= 0f and <= 1024f) && (TurnSpeed == -1f || TurnSpeed is >= 0f and <= 4096f) &&
        (Acceleration == -1f || Acceleration is >= 0f and <= 1024f) && (StoppingDistance == -1f
            || StoppingDistance is >= 0f and <= 1024f) &&
        (Radius == -1f || Radius is >= 0.001f and <= 1024f);

    internal NpcState Change(PlayerCommand action, float value, string text = null) => action switch
    {
        PlayerCommand.NpcHealth => this with { Health = value },
        PlayerCommand.NpcDamage => this with { Damage = value },
        PlayerCommand.NpcSpeed => this with { Speed = value },
        PlayerCommand.NpcRange => this with { AttackRange = value },
        PlayerCommand.NpcScale => this with { Scale = value },
        PlayerCommand.NpcFreeze => this with { Frozen = value > 0.5f },
        PlayerCommand.NpcTeam => this with { Team = (int)value },
        PlayerCommand.NpcTurnSpeed => this with { TurnSpeed = value },
        PlayerCommand.NpcAcceleration => this with { Acceleration = value },
        PlayerCommand.NpcStoppingDistance => this with { StoppingDistance = value },
        PlayerCommand.NpcRadius => this with { Radius = value },
        PlayerCommand.NpcTexture => this with { Texture = text ?? "" },
        PlayerCommand.NpcReset => new NpcState(Id),
        _ => this
    };

    internal float Value(PlayerCommand action, float fallback) => action switch
    {
        PlayerCommand.NpcHealth => Health > 0f ? Health : fallback,
        PlayerCommand.NpcDamage => Damage >= 0f ? Damage : fallback,
        PlayerCommand.NpcSpeed => Speed >= 0f ? Speed : fallback,
        PlayerCommand.NpcRange => AttackRange >= 0f ? AttackRange : fallback,
        PlayerCommand.NpcScale => Scale,
        PlayerCommand.NpcTurnSpeed => TurnSpeed >= 0f ? TurnSpeed : fallback,
        PlayerCommand.NpcAcceleration => Acceleration >= 0f ? Acceleration : fallback,
        PlayerCommand.NpcStoppingDistance => StoppingDistance >= 0f ? StoppingDistance : fallback,
        PlayerCommand.NpcRadius => Radius >= 0f ? Radius : fallback,
        _ => fallback
    };
}
