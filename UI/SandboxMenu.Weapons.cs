using Il2Cpp;
using NullServers.Network;
using NullServers.Sandbox;
using UnityEngine;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private int _weaponTab;
    private bool _weaponTargetReady;

    private void RebuildWeapons()
    {
        GameUi.Clear(_body);
        _actions.Clear();
        _themeDirty = true;
        Weapons();
    }

    private void Weapons()
    {
        _weaponIcons.Clear();
        RectTransform left = GameUi.Rect("WeaponTargets", _body);
        GameUi.Area(left, 0f, 0f, 0.29f, 1f, 3f * _ui.Unit);
        _ui.RowButton(_ui.Row(left, 0f, 52f), "Me", () =>
        {
            _target = _world.LocalId;
            _allTargets = false;
            RebuildWeapons();
        }, color: !_allTargets && _target == _world.LocalId ? new Color(0.72f, 0.86f, 0.97f) : null);
        _ui.RowButton(_ui.Row(left, 58f, 52f), "All Players", () =>
        {
            _allTargets = true;
            RebuildWeapons();
        }, color: _allTargets ? new Color(0.72f, 0.86f, 0.97f) : null).interactable = _world.IsAdmin;
        _ui.SetRow(_ui.Label(left, "Players", 23).rectTransform, 122f, 34f);
        _players = _ui.Scroll(left, "Players", 164f).content;
        _roster = null;
        _rosterAt = 0f;
        RectTransform right = GameUi.Rect("Weapons", _body);
        GameUi.Area(right, 0.31f, 0f, 1f, 1f);
        RectTransform tabs = _ui.Row(right, 0f, 48f);
        _ui.RowButton(tabs, "Give weapons", () =>
        {
            _weaponTab = 0;
            RebuildWeapons();
        }, 0f, 0.49f,
            _weaponTab == 0 ? new Color(0.72f, 0.86f, 0.97f) : null);
        _ui.RowButton(tabs, "Weapon settings", () =>
        {
            _weaponTab = 1;
            RebuildWeapons();
        }, 0.51f, 1f,
            _weaponTab == 1 ? new Color(0.72f, 0.86f, 0.97f) : null).interactable = _world.IsAdmin;
        RectTransform content = _ui.Scroll(right, "WeaponContent", 62f).content;

        if (_weaponTab == 1 && _world.IsAdmin)
        {
            WeaponSettings(content);
            return;
        }

        Canvas.ForceUpdateCanvases();
        float width = Mathf.Max(220f * _ui.Unit, content.rect.width);
        int columns = Mathf.Max(2, Mathf.FloorToInt(width / (220f * _ui.Unit)));
        float cell = width / columns;
        const float tileHeight = 132f;
        var entries = SandboxWeapons.Entries(new[] { _volume }).ToArray();

        for (int index = 0; index < entries.Length; index++)
        {
            SandboxWeapons.Entry entry = entries[index];
            Button tile = _ui.Button(content, "", () =>
            {
                if (!_world.IsAdmin && (_allTargets || _target != _world.LocalId))
                {
                    return;
                }

                _world.SetStatus("Giving " + entry.Name + "...");
                if (!_allTargets && _target == _world.LocalId)
                {
                    entry.Volume.OKFFIBPEDNK(entry.Category, entry.Option);
                }
                else
                {
                    _world.Admin(PlayerCommand.GiveWeapon, _target, _allTargets ? 1f : 0f, entry.Resource);
                }
            });
            RectTransform rect = tile.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(index % columns * cell, -(index / columns) * (tileHeight + 10f) * _ui.Unit);
            rect.sizeDelta = new Vector2(cell - 9f * _ui.Unit, tileHeight * _ui.Unit);
            WeaponTile(rect, entry);
        }

        _ui.Height(content, Mathf.Ceil(entries.Length / (float)columns) * (tileHeight + 10f));
    }

    private void WeaponTile(RectTransform tile, SandboxWeapons.Entry entry)
    {
        RectTransform frame = GameUi.Rect("WeaponPicture", tile);
        GameUi.Area(frame, 0.05f, 0.3f, 0.95f, 0.95f);
        RectTransform picture = GameUi.Rect("Picture", frame);
        GameUi.Area(picture, 0f, 0f, 1f, 1f);

        if (entry.Image)
        {
            Image image = _ui.Image(picture, Color.white, false);
            image.sprite = entry.Image;
            image.preserveAspect = true;
        }
        else
        {
            AspectRatioFitter fitter = GameUi.Add<AspectRatioFitter>(picture.gameObject);
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = WeaponIcons.Aspect;
            RawImage image = GameUi.Add<RawImage>(picture.gameObject);
            image.raycastTarget = false;
            image.texture = WeaponIcons.Cached(entry.Resource);
            image.enabled = image.texture;
            _weaponIcons.Add((image, entry.Resource));
        }

        Text caption = _ui.Label(tile, entry.Name, 19, TextAnchor.MiddleCenter);
        GameUi.Area(caption.rectTransform, 0.03f, 0.02f, 0.97f, 0.3f);
    }

    private void UpdateWeaponIcons()
    {
        foreach (var icon in _weaponIcons)
        {
            if (!icon.Image || icon.Image.texture || !WeaponIcons.Pending(icon.Resource))
            {
                continue;
            }

            icon.Image.texture = WeaponIcons.Render(icon.Resource);
            icon.Image.enabled = icon.Image.texture;
            return;
        }
    }

    private void WeaponCategories(Volume volume)
    {
        int shown = SandboxWeapons.Category(volume);
        for (int index = 0; index < volume.Categories.Count && index < volume.CategoryButtons.Count; index++)
        {
            if (!volume.Categories[index].isWeapon)
            {
                continue;
            }

            RectTransform rect = volume.CategoryButtons[index];
            if (!rect)
            {
                continue;
            }

            bool visible = index == shown;
            rect.name = visible ? "NullFrameWeapons" : "NullFrameWeaponHidden";
            rect.gameObject.SetActive(visible);
            UI_Button native = rect.GetComponent<UI_Button>();

            if (native)
            {
                native.enabled = false;
            }

            if (!visible)
            {
                continue;
            }

            foreach (TranslateText translation in rect.GetComponentsInChildren<TranslateText>(true))
            {
                translation.enabled = false;
                UnityEngine.Object.DestroyImmediate(translation);
            }

            foreach (Text text in rect.GetComponentsInChildren<Text>(true))
            {
                text.text = "Weapons";
            }

            Button button = rect.GetComponent<Button>();
            if (button)
            {
                GameUi.OnClick(button, () => Open(volume, 5));
            }
        }
    }

    private void WeaponSettings(RectTransform content)
    {
        PlayerEffects effects = Targeted();
        float y = 0f;
        foreach (var option in new[] { ("Fire rate", PlayerCommand.FireRate, effects.FireRate), ("Recoil", PlayerCommand.Recoil, effects.Recoil),
            ("Reload speed", PlayerCommand.ReloadSpeed, effects.ReloadSpeed), ("Bullet spread", PlayerCommand.Spread, effects.Spread),
            ("Magazine size", PlayerCommand.Magazine, effects.Magazine), ("Shotgun pellets", PlayerCommand.Pellets, effects.Pellets),
            ("Launcher projectile speed", PlayerCommand.ProjectileSpeed, effects.ProjectileSpeed) })
        {
            PlayerNumber(content, y, option.Item1 + " multiplier", option.Item2, option.Item3);
            y += 58f;
        }

        LiveButton(
            _ui.Row(content, y),
            () => OnOff("Infinite ammo", Targeted().InfiniteAmmo),
            () => PlayerChange(PlayerCommand.InfiniteAmmo));
        y += 60f;
        LiveButton(
            _ui.Row(content, y),
            () => "Fire mode: " + Targeted().FireMode switch
            {
                WeaponFireMode.Automatic => "Automatic",
                WeaponFireMode.Single => "Single shot",
                _ => "Weapon default"
            },
            () => PlayerChange(PlayerCommand.FireMode, ((int)Targeted().FireMode + 1) % 3));
        y += 60f;
        _ui.RowButton(_ui.Row(content, y), "Reset weapon settings", () => PlayerChange(PlayerCommand.ResetWeapons));
        _ui.Height(content, y + 62f);
    }
}
