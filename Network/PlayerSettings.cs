namespace NullServers.Network;

internal static class PlayerSettings
{
    internal static bool ValidScale(float value) => value is >= 0.001f and <= 1024f;

    internal static bool ValidScale(Point3 value) =>
        value != null && ValidScale(value.X) && ValidScale(value.Y) && ValidScale(value.Z);

    internal static bool ValidModifier(float value, bool allowZero = false) =>
        value >= (allowZero ? 0f : 0.001f) && value <= 256f;

    internal static bool ValidFieldOfView(float value) => value == 0f || value is >= 1f and <= 180f;

    internal static string Change(PlayerEffects current, SandboxCommand command, out PlayerEffects effects)
    {
        effects = current;
        switch (command.Action)
        {
            case PlayerCommand.Scale:
                if (!ValidScale(command.Value))
                {
                    return "Player scale is outside the supported physics range.";
                }

                effects = effects with
                {
                    Scale = command.Value
                };
                break;
            case PlayerCommand.Fly:
                effects = effects with
                {
                    Fly = !effects.Fly
                };
                break;
            case PlayerCommand.Freeze:
                effects = effects with
                {
                    Frozen = !effects.Frozen,
                    FreezePosition = null
                };
                break;
            case PlayerCommand.Invincible:
                effects = effects with
                {
                    Invincible = !effects.Invincible
                };
                break;
            case PlayerCommand.Ghost:
                effects = effects with
                {
                    Ghost = !effects.Ghost
                };
                break;
            case PlayerCommand.Visible:
                effects = effects with
                {
                    Visible = !effects.Visible
                };
                break;
            case PlayerCommand.Speed:
            case PlayerCommand.MoveSpeed:
            case PlayerCommand.RunSpeed:
                if (!ValidModifier(command.Value))
                {
                    return "Speed multiplier is outside the supported physics range.";
                }

                effects = command.Action switch
                {
                    PlayerCommand.MoveSpeed => effects with
                    {
                        Speed = command.Value,
                        RunSpeed = effects.RunSpeed
                        ?? effects.Speed
                    },
                    PlayerCommand.RunSpeed => effects with { RunSpeed = command.Value },
                    _ => effects with { Speed = command.Value, RunSpeed = null }
                };
                break;
            case PlayerCommand.Jump:
                if (!ValidModifier(command.Value, allowZero: true))
                {
                    return "Jump is outside the supported range.";
                }

                effects = effects with
                {
                    Jump = command.Value
                };
                break;
            case PlayerCommand.Gravity:
                if (!ValidModifier(command.Value, allowZero: true))
                {
                    return "Gravity is outside the supported range.";
                }

                effects = effects with
                {
                    Gravity = command.Value
                };
                break;
            case PlayerCommand.FieldOfView:
                if (!ValidFieldOfView(command.Value))
                {
                    return "Camera FOV must be 1–180 degrees, or 0 for the default.";
                }

                effects = effects with
                {
                    FieldOfView = command.Value
                };
                break;
            case PlayerCommand.InfiniteAmmo:
                effects = effects with
                {
                    InfiniteAmmo = !effects.InfiniteAmmo
                };
                break;
            case PlayerCommand.FireRate:
                if (!ValidModifier(command.Value))
                {
                    return "Fire rate is outside the supported range.";
                }

                effects = effects with
                {
                    FireRate = command.Value
                };
                break;
            case PlayerCommand.Recoil:
                if (!ValidModifier(command.Value, allowZero: true))
                {
                    return "Recoil is outside the supported range.";
                }

                effects = effects with
                {
                    Recoil = command.Value
                };
                break;
            case PlayerCommand.PartScale:
                if (!Enum.IsDefined(typeof(ModelPart), (int)command.Value)
                    || command.Value != (int)command.Value
                    || command.Position == null)
                {
                    return "Choose a model part and its X/Y/Z scale.";
                }

                var parts = (effects.Parts ?? new ModelParts()).Set((ModelPart)(int)command.Value, command.Position);
                if (!parts.Valid)
                {
                    return "Model part scale is outside the supported physics range.";
                }

                effects = effects with
                {
                    Parts = parts
                };
                break;
            case PlayerCommand.ReloadSpeed:
                if (!ValidModifier(command.Value))
                {
                    return "Reload speed is outside the supported range.";
                }

                effects = effects with
                {
                    ReloadSpeed = command.Value
                };
                break;
            case PlayerCommand.Spread:
                if (!ValidModifier(command.Value, allowZero: true))
                {
                    return "Spread is outside the supported range.";
                }

                effects = effects with
                {
                    Spread = command.Value
                };
                break;
            case PlayerCommand.Magazine:
                if (!ValidModifier(command.Value))
                {
                    return "Magazine size is outside the supported range.";
                }

                effects = effects with
                {
                    Magazine = command.Value
                };
                break;
            case PlayerCommand.Pellets:
                if (!ValidModifier(command.Value))
                {
                    return "Pellets is outside the supported range.";
                }

                effects = effects with
                {
                    Pellets = command.Value
                };
                break;
            case PlayerCommand.ProjectileSpeed:
                if (!ValidModifier(command.Value))
                {
                    return "Projectile speed is outside the supported range.";
                }

                effects = effects with
                {
                    ProjectileSpeed = command.Value
                };
                break;
            case PlayerCommand.FireMode:
                if (command.Value != (int)command.Value || !Enum.IsDefined((WeaponFireMode)(int)command.Value))
                {
                    return "Choose a supported fire mode.";
                }

                effects = effects with
                {
                    FireMode = (WeaponFireMode)(int)command.Value
                };
                break;
            case PlayerCommand.ResetParts:
                effects = effects with
                {
                    Parts = null
                };
                break;
            case PlayerCommand.ResetWeapons:
                effects = effects with
                {
                    FireRate = 1f,
                    Recoil = 1f,
                    InfiniteAmmo = false,
                    ReloadSpeed = 1f,
                    Spread = 1f,
                    Magazine = 1f,
                    Pellets = 1f,
                    ProjectileSpeed = 1f,
                    FireMode = WeaponFireMode.Default
                };
                break;
            case PlayerCommand.Reset:
                effects = new PlayerEffects(effects.Id);
                break;
        }

        return null;
    }

    internal static PlayerEffects Merge(
        PlayerEffects current,
        PlayerEffects settings,
        PlayerCommand action,
        int part = -1) => action switch
        {
            PlayerCommand.PartScale => current with
            {
                Parts = part < 0
                ? settings.Parts
                : (current.Parts ?? new ModelParts()).Set((ModelPart)part, settings.Parts.Get((ModelPart)part))
            },
            PlayerCommand.ReloadSpeed => current with { ReloadSpeed = settings.ReloadSpeed },
            PlayerCommand.Spread => current with { Spread = settings.Spread },
            PlayerCommand.Magazine => current with { Magazine = settings.Magazine },
            PlayerCommand.Pellets => current with { Pellets = settings.Pellets },
            PlayerCommand.ProjectileSpeed => current with { ProjectileSpeed = settings.ProjectileSpeed },
            PlayerCommand.FireMode => current with { FireMode = settings.FireMode },
            PlayerCommand.Fly => current with { Fly = settings.Fly },
            PlayerCommand.Freeze => current with
            {
                Frozen = settings.Frozen,
                FreezePosition = settings.Frozen
                ? current.FreezePosition
                : null
            },
            PlayerCommand.Invincible => current with { Invincible = settings.Invincible },
            PlayerCommand.Ghost => current with { Ghost = settings.Ghost },
            PlayerCommand.Scale => current with { Scale = settings.Scale },
            PlayerCommand.Speed => current with { Speed = settings.Speed, RunSpeed = null },
            PlayerCommand.MoveSpeed => current with
            {
                Speed = settings.Speed,
                RunSpeed = current.RunSpeed
                ?? current.Speed
            },
            PlayerCommand.RunSpeed => current with { RunSpeed = settings.RunSpeed },
            PlayerCommand.Jump => current with { Jump = settings.Jump },
            PlayerCommand.Gravity => current with { Gravity = settings.Gravity },
            PlayerCommand.FieldOfView => current with { FieldOfView = settings.FieldOfView },
            PlayerCommand.InfiniteAmmo => current with { InfiniteAmmo = settings.InfiniteAmmo },
            PlayerCommand.FireRate => current with { FireRate = settings.FireRate },
            PlayerCommand.Recoil => current with { Recoil = settings.Recoil },
            PlayerCommand.Visible => current with { Visible = settings.Visible },
            PlayerCommand.ResetParts => current with { Parts = null },
            PlayerCommand.ResetWeapons => current with { FireRate = 1f, Recoil = 1f, InfiniteAmmo = false, ReloadSpeed = 1f, Spread = 1f, Magazine = 1f, Pellets = 1f, ProjectileSpeed = 1f, FireMode = WeaponFireMode.Default },
            PlayerCommand.Reset => new PlayerEffects(current.Id),
            _ => current
        };
}
