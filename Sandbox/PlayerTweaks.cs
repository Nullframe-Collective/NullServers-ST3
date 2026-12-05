using Il2Cpp;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed class PlayerTweaks
{
    private Camera _fovCamera;
    private float _stockFov;
    private FPScontroller _controller;
    private float _walk;
    private float _run;
    private float _jump;
    private float _moveSpeed = 1f;
    private float _runSpeed = 1f;

    private sealed record WeaponDefaults(WeaponScript Weapon, float Fire, float Shot, float Melee, float Recoil, float Shake,
        float Reload, float ShotReload, float Spread, float AimSpread, float ShotSpread, int Clip, int ShotClip, int Pellets, int ProjectileSpeed, float LauncherReload, bool SingleFire);

    private readonly Dictionary<IntPtr, WeaponDefaults> _weapons = new();
    private readonly Dictionary<IntPtr, (Renderer Renderer, bool Enabled)> _hidden = new();

    internal void Movement(FPScontroller controller, PlayerEffects effects)
    {
        if (_controller != controller)
        {
            RestoreController();
            _controller = controller;
            _moveSpeed = _runSpeed = 1f;

            if (controller?.Movement != null)
            {
                _walk = controller.Movement.WalkSpeedNow;
                _run = controller.Movement.RunSpeedNow;
                _jump = controller.Jumping?.baseHeightNow ?? 0f;
            }
        }

        if (!controller || controller.Movement == null)
        {
            return;
        }

        SetSpeed(controller, effects.Speed, effects.RunSpeed ?? effects.Speed);

        if (controller.Jumping != null)
        {
            controller.Jumping.baseHeightNow = _jump * effects.Jump;
        }
    }

    internal void Visibility(PlayerNetworkController player, bool visible)
    {
        foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(true))
        {
            if (!visible)
            {
                if (!_hidden.ContainsKey(renderer.Pointer))
                {
                    _hidden[renderer.Pointer] = (renderer, renderer.enabled);
                }

                renderer.enabled = false;
            }
            else if (_hidden.Remove(renderer.Pointer, out var saved))
            {
                renderer.enabled = saved.Enabled;
            }
        }
    }

    internal void Weapon(WeaponScript weapon, PlayerEffects effects)
    {
        if (!weapon)
        {
            return;
        }

        if (!_weapons.TryGetValue(weapon.Pointer, out var state))
        {
            state = new WeaponDefaults(weapon, weapon.Automatic?.fireRate ?? 0f, weapon.Shotgun?.fireRate ?? 0f,
                weapon.Melee?.fireRate ?? 0f, weapon.RecoilSettings?.recoilPower
                    ?? 0f, weapon.RecoilSettings?.shakeAmount ?? 0f,
                weapon.Automatic?.reloadTime ?? 0f, weapon.Shotgun?.reloadTime ?? 0f,
                weapon.Automatic?.NoAimErrorAngle
                    ?? 0f, weapon.Automatic?.AimErrorAngle ?? 0f, weapon.Shotgun?.errorAngle ?? 0f,
                weapon.Automatic == null
                    ? 0
                    : (int)weapon.Automatic.bulletsPerClip, weapon.Shotgun == null
                        ? 0
                        : (int)weapon.Shotgun.bulletsPerClip,
                weapon.Shotgun?.fractions ?? 0, weapon.Launcher?.initialSpeed ?? 0, weapon.Launcher?.reloadTime ?? 0f,
                weapon.SingleFire);
            _weapons[weapon.Pointer] = state;
        }

        bool singleFire = effects.FireMode switch
        {
            WeaponFireMode.Automatic => false,
            WeaponFireMode.Single => true,
            _ => state.SingleFire
        };
        if (weapon.SingleFire != singleFire)
        {
            weapon.SingleFire = singleFire;
        }

        if (weapon.Automatic is { } automatic)
        {
            automatic.fireRate = state.Fire / effects.FireRate;
            automatic.reloadTime = state.Reload / effects.ReloadSpeed;
            automatic.NoAimErrorAngle = state.Spread * effects.Spread;
            automatic.AimErrorAngle = state.AimSpread * effects.Spread;
            automatic.bulletsPerClip = effects.Magazine == 1f
                ? state.Clip
                : Math.Clamp(Mathf.RoundToInt(state.Clip * effects.Magazine), 1, 100000);
            automatic.bulletsLeft = Math.Min((int)automatic.bulletsLeft, (int)automatic.bulletsPerClip);

            if (effects.InfiniteAmmo)
            {
                automatic.bulletsLeft = automatic.bulletsPerClip;
                automatic.clips = Math.Max(automatic.clips, 99);
            }
        }

        if (weapon.Shotgun is { } shotgun)
        {
            shotgun.fireRate = state.Shot / effects.FireRate;
            shotgun.reloadTime = state.ShotReload / effects.ReloadSpeed;
            shotgun.errorAngle = state.ShotSpread * effects.Spread;
            shotgun.fractions = effects.Pellets == 1f
                ? state.Pellets
                : Math.Clamp(Mathf.RoundToInt(state.Pellets * effects.Pellets), 1, 256);
            shotgun.bulletsPerClip = effects.Magazine == 1f
                ? state.ShotClip
                : Math.Clamp(Mathf.RoundToInt(state.ShotClip * effects.Magazine), 1, 100000);
            shotgun.bulletsLeft = Math.Min((int)shotgun.bulletsLeft, (int)shotgun.bulletsPerClip);

            if (effects.InfiniteAmmo)
            {
                shotgun.bulletsLeft = shotgun.bulletsPerClip;
                shotgun.clips = Math.Max(shotgun.clips, 99);
            }
        }

        if (weapon.Launcher is { } launcher)
        {
            launcher.reloadTime = state.LauncherReload / effects.ReloadSpeed;
            launcher.initialSpeed = effects.ProjectileSpeed == 1f
                ? state.ProjectileSpeed
                : Math.Clamp(Mathf.RoundToInt(state.ProjectileSpeed * effects.ProjectileSpeed), 1, 20000);

            if (effects.InfiniteAmmo)
            {
                launcher.ammoCount = Math.Max(launcher.ammoCount, 99);
            }
        }

        if (weapon.Melee is { } melee)
        {
            melee.fireRate = state.Melee / effects.FireRate;
        }

        if (weapon.RecoilSettings is { } recoil)
        {
            recoil.recoilPower = state.Recoil * effects.Recoil;
            recoil.shakeAmount = state.Shake * effects.Recoil;
        }
    }

    internal bool HasSpeedOverride(FPScontroller controller) => _controller == controller
        && (_moveSpeed > 1f || _runSpeed > 1f);

    private void SetSpeed(FPScontroller controller, float moveSpeed, float runSpeed)
    {
        if (moveSpeed == _moveSpeed && runSpeed == _runSpeed)
        {
            return;
        }

        var movement = controller.Movement;
        float moveRatio = moveSpeed / _moveSpeed;
        float activeRatio = controller.Running ? runSpeed / _runSpeed : moveRatio;
        movement.WalkSpeedNow = _walk * moveSpeed;
        movement.RunSpeedNow = _run * runSpeed;
        movement.maxForwardSpeedNow *= activeRatio;
        movement.maxSidewaysSpeedNow *= activeRatio;
        movement.maxBackwardsSpeedNow *= moveRatio;
        _moveSpeed = moveSpeed;
        _runSpeed = runSpeed;
    }

    private void RestoreController()
    {
        if (!_controller || _controller.Movement == null)
        {
            return;
        }

        SetSpeed(_controller, 1f, 1f);

        if (_controller.Jumping != null)
        {
            _controller.Jumping.baseHeightNow = _jump;
        }

        _controller = null;
    }

    internal float? OverrideWeaponFov(WeaponScript weapon, Camera camera, float requested)
    {
        if (!camera || camera.orthographic || camera.targetTexture)
        {
            return null;
        }

        float original = weapon.HipFireFov;
        if (!(original is >= 1f and < 180f))
        {
            return null;
        }

        if (_fovCamera != camera)
        {
            _fovCamera = camera;
            _stockFov = original;
        }

        weapon.HipFireFov = Math.Min(requested, 179f);
        return original;
    }

    internal void RestoreNewWeaponFov(WeaponScript weapon)
    {
        if (_fovCamera && _fovCamera == Camera.main && weapon.PlayerController)
        {
            weapon.HipFireFov = _stockFov;
        }
    }

    internal void Clear()
    {
        _fovCamera = null;
        RestoreController();
        foreach (var value in _hidden.Values)
        {
            if (value.Renderer)
            {
                value.Renderer.enabled = value.Enabled;
            }
        }

        _hidden.Clear();
        foreach (var state in _weapons.Values.ToArray())
        {
            if (state.Weapon)
            {
                Weapon(state.Weapon, new PlayerEffects(0));
            }
        }

        _weapons.Clear();
    }
}
