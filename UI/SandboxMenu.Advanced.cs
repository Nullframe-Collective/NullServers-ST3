using System.Globalization;
using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Network;
using NullServers.Room;
using NullServers.Sandbox;
using UnityEngine;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private bool _allTargets;
    private int _advancedTab;

    private PlayerEffects Targeted() => _allTargets ? _world.DefaultEffects : _world.Effects(_target);

    private void RebuildAdvanced()
    {
        GameUi.Clear(_body);
        _actions.Clear();
        _themeDirty = true;
        Advanced();
    }

    private void Advanced()
    {
        RectTransform left = GameUi.Rect("PlayerColumn", _body);
        GameUi.Area(left, 0f, 0f, 0.29f, 1f, 3f * _ui.Unit);
        _ui.RowButton(_ui.Row(left, 0f, 52f), "All Players", () =>
        {
            _allTargets = true;
            RebuildAdvanced();
        }, color: _allTargets ? new Color(0.72f, 0.86f, 0.97f) : null);
        _ui.SetRow(_ui.Label(left, "Players", 23).rectTransform, 64f, 34f);
        _players = _ui.Scroll(left, "Players", 106f).content;
        _roster = null;
        _rosterAt = 0f;
        RectTransform right = GameUi.Rect("Actions", _body);
        GameUi.Area(right, 0.31f, 0f, 1f, 1f);
        RectTransform tabs = _ui.Row(right, 0f, 48f);
        string[] names = ["Controller", "Model parts"];
        _advancedTab = Math.Clamp(_advancedTab, 0, names.Length - 1);

        for (int index = 0; index < names.Length; index++)
        {
            int selected = index;
            _ui.RowButton(tabs, names[index], () =>
            {
                _advancedTab = selected;
                RebuildAdvanced();
            }, index / (float)names.Length, (index + 1) / (float)names.Length - 0.01f, index == _advancedTab
                ? new Color(0.72f, 0.86f, 0.97f)
                : null);
        }

        RectTransform content = _ui.Scroll(right, "PlayerSettings", 62f).content;
        if (_advancedTab == 1)
        {
            ModelSettings(content);
            return;
        }

        PlayerEffects selectedEffects = Targeted();
        float y = 0f;
        foreach (var option in new[] { ("Model size", PlayerCommand.Scale, selectedEffects.Scale),
            ("Move Speed (×)", PlayerCommand.MoveSpeed, selectedEffects.Speed),
            ("Run Speed (×)", PlayerCommand.RunSpeed, selectedEffects.RunSpeed ?? selectedEffects.Speed),
            ("Jump height", PlayerCommand.Jump, selectedEffects.Jump), ("Player gravity", PlayerCommand.Gravity, selectedEffects.Gravity),
            ("Camera FOV (1–180°, 0 = default)", PlayerCommand.FieldOfView, selectedEffects.FieldOfView),
            ("Health", PlayerCommand.SetHealth, !_allTargets ? _world.PlayerHealth(_target) : 100f) })
        {
            PlayerNumber(content, y, option.Item1, option.Item2, option.Item3);
            y += 58f;
        }

        foreach (var item in new[] { ("Flight", PlayerCommand.Fly), ("Freeze", PlayerCommand.Freeze), ("Invincible", PlayerCommand.Invincible), ("Ghost camera", PlayerCommand.Ghost), ("Model visible", PlayerCommand.Visible) })
        {
            var action = item;
            LiveButton(_ui.Row(content, y), () => OnOff(action.Item1, action.Item2 switch
            {
                PlayerCommand.Fly => Targeted().Fly,
                PlayerCommand.Freeze => Targeted().Frozen,
                PlayerCommand.Invincible => Targeted().Invincible,
                PlayerCommand.Ghost => Targeted().Ghost,
                _ => Targeted().Visible
            }), () => PlayerChange(action.Item2));
            y += 56f;
        }

        LiveButton(
            _ui.Row(content, y),
            () => OnOff("Keep nicknames when UI is hidden (F8)", PhotoMode.KeepNames),
            () => PhotoMode.KeepNames = !PhotoMode.KeepNames);
        y += 62f;

        if (!_allTargets)
        {
            foreach (var item in new[] { ("Heal", PlayerCommand.Heal), ("Bring here", PlayerCommand.Bring), ("Go to player", PlayerCommand.GoTo),
                ("Launch upwards", PlayerCommand.Launch), ("Respawn", PlayerCommand.Respawn), ("Kill", PlayerCommand.Kill), ("Remove character", PlayerCommand.Remove) })
            {
                var action = item;
                Button button = _ui.RowButton(_ui.Row(content, y), action.Item1, () => PlayerChange(action.Item2));
                _actions.Add((button, action.Item2, action.Item1));
                y += 56f;
            }

            RectTransform row = _ui.Row(content, y);
            var name = _ui.Field(row, 0f, 0.65f, "", "New nickname", limit: Players.PlayerProfile.NameLimit);
            _ui.RowButton(row, "Rename", () => _world.Admin(PlayerCommand.Rename, _target, text: name.text), 0.67f);
            y += 58f;
        }

        _ui.RowButton(_ui.Row(content, y), "Reset player / weapon effects", () => PlayerChange(PlayerCommand.Reset));
        y += 60f;
        _ui.RowButton(
            _ui.Row(content, y),
            "Clear all building objects",
            () => _world.Submit(_world.Message(SandboxKind.Clear)));
        _ui.Height(content, y + 62f);
    }

    private void PlayerChange(PlayerCommand action, float value = 0f, Point3 position = null) =>
        _world.Admin(action, _target, value, _allTargets ? "all" : null, position);

    private void PlayerNumber(RectTransform content, float y, string title, PlayerCommand action, float value)
    {
        RectTransform row = _ui.Row(content, y);
        GameUi.Area(_ui.Label(row, title, 21).rectTransform, 0f, 0f, 0.42f, 1f);
        InputField input = _ui.Field(row, 0.44f, 0.68f, value.ToString("G", CultureInfo.InvariantCulture), "1");
        _ui.RowButton(row, "Apply", () =>
        {
            if (Number(input.text, out float changed))
            {
                PlayerChange(action, changed);
            }
        }, 0.7f);
    }

    private void ModelSettings(RectTransform content)
    {
        _ui.Label(_ui.Row(content, 0f, 65f), "Scale each part on X / Y / Z. Custom rigs use matching bone names.", 21);
        float y = 76f;

        foreach (ModelPart part in Enum.GetValues<ModelPart>())
        {
            ModelPart selected = part;
            Point3 value = Targeted().Parts?.Get(part) ?? new Point3(1f, 1f, 1f);
            RectTransform row = _ui.Row(content, y);
            GameUi.Area(_ui.Label(row, part.ToString(), 21).rectTransform, 0f, 0f, 0.28f, 1f);
            InputField x = _ui.Field(row, 0.29f, 0.43f, value.X.ToString("G", CultureInfo.InvariantCulture), "X");
            InputField v = _ui.Field(row, 0.44f, 0.58f, value.Y.ToString("G", CultureInfo.InvariantCulture), "Y");
            InputField z = _ui.Field(row, 0.59f, 0.73f, value.Z.ToString("G", CultureInfo.InvariantCulture), "Z");
            _ui.RowButton(row, "Apply", () =>
            {
                if (Number(x.text, out float a) && Number(v.text, out float c) && Number(z.text, out float d))
                {
                    PlayerChange(PlayerCommand.PartScale, (int)selected, new Point3(a, c, d));
                }
            }, 0.76f);
            y += 62f;
        }

        _ui.RowButton(_ui.Row(content, y), "Reset model parts", () => PlayerChange(PlayerCommand.ResetParts));
        _ui.Height(content, y + 62f);
    }

    private bool _allNpcs;

    private void NpcSettings(RectTransform content, float y)
    {
        _ui.Label(_ui.Row(content, y), "NPC SETTINGS", 22).fontStyle = FontStyle.Bold;
        y += 50f;
        _ui.RowButton(_ui.Row(content, y), "NPC target: " + (_allNpcs
            ? "ALL NPCs (also new ones)"
            : _npcTarget >= 0 ? "NPC #" + _npcTarget : "NO NPC UNDER CROSSHAIR"), () =>
        {
            _allNpcs = !_allNpcs;
            GameUi.Clear(_body);
            NpcPage(_tab == 4);
        });
        y += 58f;

        void Send(PlayerCommand action, float value = 0f)
        {
            int target = _allNpcs ? 0 : _npcTarget >= 0 ? _npcTarget : Sandbox.NpcSettings.Aimed();
            if (target < 0)
            {
                _world.SetStatus("Aim directly at a living NPC before opening the console.");
                return;
            }

            _world.Admin(action, target, value, _allNpcs ? "all" : null);
        }

        foreach (var option in new[] { ("Maximum health", PlayerCommand.NpcHealth, "100"), ("Damage", PlayerCommand.NpcDamage, "20"),
            ("Movement speed", PlayerCommand.NpcSpeed, "3.5"), ("Attack range", PlayerCommand.NpcRange, "2.5"),
            ("Model size", PlayerCommand.NpcScale, "1"), ("Turn speed", PlayerCommand.NpcTurnSpeed, "120"),
            ("Acceleration", PlayerCommand.NpcAcceleration, "8"), ("Stopping distance", PlayerCommand.NpcStoppingDistance, "0"),
            ("Navigation radius", PlayerCommand.NpcRadius, "0.5") })
        {
            var selected = option;
            var row = _ui.Row(content, y);
            GameUi.Area(_ui.Label(row, selected.Item1, 21).rectTransform, 0f, 0f, 0.42f, 1f);
            int target = _npcTarget >= 0 ? _npcTarget : Sandbox.NpcSettings.Aimed();
            float current = Sandbox.NpcSettings.Value(
                selected.Item2,
                target,
                _allNpcs,
                float.Parse(selected.Item3, CultureInfo.InvariantCulture));
            var input = _ui.Field(
                row,
                0.44f,
                0.68f,
                current.ToString("G", CultureInfo.InvariantCulture),
                selected.Item3);
            Button apply = _ui.RowButton(row, "Apply", () =>
            {
                if (!Number(input.text, out float value))
                {
                    return;
                }

                string error = Sandbox.NpcSettings.Limits(selected.Item2, value);
                if (error != null)
                {
                    _world.SetStatus(error);
                    return;
                }

                Send(selected.Item2, value);
            }, 0.7f);
            bool supported = _allNpcs
                || !Sandbox.NpcSettings.Playable(target)
                || !Sandbox.NpcSettings.Navigation(selected.Item2);
            input.interactable = apply.interactable = supported;
            y += 58f;
        }

        var team = _ui.Row(content, y);
        _ui.RowButton(team, "Enemy", () => Send(PlayerCommand.NpcTeam, 1f), 0f, 0.49f);
        _ui.RowButton(team, "Ally", () => Send(PlayerCommand.NpcTeam, 0f), 0.51f, 1f);
        y += 58f;
        var freeze = _ui.Row(content, y);
        _ui.RowButton(freeze, "Freeze AI", () => Send(PlayerCommand.NpcFreeze, 1f), 0f, 0.49f);
        _ui.RowButton(freeze, "Unfreeze AI", () => Send(PlayerCommand.NpcFreeze, 0f), 0.51f, 1f);
        y += 58f;
        _ui.Label(_ui.Row(content, y), "Custom texture (PNG / JPEG / GIF URL)", 21);
        y += 52f;
        var textureRow = _ui.Row(content, y);
        InputField texture = _ui.Field(
            textureRow,
            0f,
            0.74f,
            Sandbox.NpcSettings.Texture(_npcTarget, _allNpcs),
            "https://.../texture.png",
            limit: Customization.Appearance.UrlLimit);
        _ui.RowButton(textureRow, "Apply", () =>
        {
            int target = _allNpcs ? 0 : _npcTarget;
            if (target < 0)
            {
                _world.SetStatus("Aim at an NPC or choose My monster first.");
                return;
            }

            _world.Admin(PlayerCommand.NpcTexture, target, _allNpcs ? 1f : 0f, texture.text.Trim());
        }, 0.76f);
        y += 58f;
        _ui.RowButton(_ui.Row(content, y), "Restore original textures", () =>
        {
            int target = _allNpcs ? 0 : _npcTarget;
            if (target >= 0)
            {
                _world.Admin(PlayerCommand.NpcTexture, target, _allNpcs ? 1f : 0f, "");
            }
        });
        y += 58f;
        Text textureStatus = _ui.Label(_ui.Row(content, y, 78f), "", 20);
        _liveLabels.Add((textureStatus, () => _world.Npcs.TextureStatus(_npcTarget, _allNpcs)));
        y += 88f;
        _ui.Label(
            _ui.Row(content, y, 62f),
            "PNG / JPEG: 8 MB. GIF: 16 MB, automatically sized to fit animation memory. Up to 2048 × 2048; uses the model's UV layout.",
            20);
        y += 72f;
        _ui.RowButton(_ui.Row(content, y), "Reset NPC settings", () => Send(PlayerCommand.NpcReset));
        y += 58f;
        _ui.Label(
            _ui.Row(content, y, 60f),
            "Collect AI uses its native healthless AI. All NPCs also applies to future spawns.",
            20);
        _ui.Height(content, y + 70f);
    }

    private void RefreshPlayers()
    {
        var players = _world.Players;
        string roster = string.Join("|", players.Select(player => player.Id + ":" + player.Nickname))
            + ":"
            + _target
            + ":"
            + _allTargets
            + ":"
            + _tab
            + ":"
            + _world.IsAdmin;

        if (_roster != roster)
        {
            _roster = roster;
            _themeDirty = true;
            GameUi.Clear(_players);

            if (!players.Any(player => player.Id == _target))
            {
                _target = players.FirstOrDefault()?.Id ?? 0;
            }

            float y = 0f;
            foreach (RoomPlayer player in players)
            {
                int id = player.Id;
                Button button = _ui.Button(_players, player.Nickname + (id == 0 ? " (Host)" : ""), () =>
                {
                    _target = id;
                    _allTargets = false;

                    if (_tab == 5)
                    {
                        RebuildWeapons();
                    }
                    else
                    {
                        RebuildAdvanced();
                    }
                }, !_allTargets && id == _target ? new Color(0.72f, 0.86f, 0.97f) : Color.white);
                button.interactable = _tab != 5 || _world.IsAdmin || id == _world.LocalId;
                _ui.SetRow(button.GetComponent<RectTransform>(), y, 62f);
                y += 68f;
            }

            _ui.Height(_players, y);
        }

        foreach (var action in _actions)
        {
            if (action.Button)
            {
                action.Button.interactable = _world.IsAdmin && (_world.IsHost || _target != 0);
            }
        }
    }
}
