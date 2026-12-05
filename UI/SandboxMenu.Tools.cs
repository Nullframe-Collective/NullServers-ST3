using System.Globalization;
using NullServers.Network;
using NullServers.Sandbox;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private void ToolSettings()
    {
        var content = _ui.Scroll(_body, "HandTools", 168f).content;
        _ui.Label(_ui.Row(content, 0f), "Grid step (0 = free placement)", 23);
        _ui.Input(_ui.Row(content, 50f), _world.Building.Grid.ToString(CultureInfo.InvariantCulture), "0", value =>
        {
            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float step) &&
                float.IsFinite(step) && step is >= 0f and <= 1024f)
            {
                _world.Building.Grid = step;
            }
        });
        _ui.RowButton(_ui.Row(content, 108f), "Reload custom prop packs", () =>
        {
            _world.Assets.LoadPropPacks();
            _world.SetStatus(_world.Assets.PackError ?? "Custom prop packs loaded.");
        });
        LiveButton(
            _ui.Row(content, 174f),
            () => OnOff("Show placement grid (F7)", _world.Building.ShowGrid),
            () => _world.Building.ShowGrid = !_world.Building.ShowGrid);
        float y = 236f;
        _ui.Label(
            _ui.Row(content, y, 100f),
            "F6: next hand tool. Shift+F6: previous. Rope / Weld: click two props. Unrope: remove a prop's ropes. RemoveRagdoll: delete an aimed corpse (administrators).",
            22);
        y += 114f;
        _ui.Label(_ui.Row(content, y), "ROPE SETTINGS", 22).fontStyle = UnityEngine.FontStyle.Bold;
        y += 52f;
        _ui.Label(_ui.Row(content, y), "Length in metres (0 = distance between anchors)", 21);
        y += 48f;
        _ui.Input(_ui.Row(
            content,
            y), _world.Building.RopeLength.ToString(CultureInfo.InvariantCulture), "0 = auto", value =>
        {
            if (Number(value, out float length)
                && (length == 0f || length is >= RopeState.MinLength and <= RopeState.MaxLength))
            {
                _world.Building.RopeLength = length;
            }
        });
        y += 60f;
        MediaNumber(content, y, "Rope width (m)", _world.Building.RopeWidth, value =>
        {
            if (RopeState.ValidWidth(value))
            {
                _world.Building.RopeWidth = value;
            }
        });
        y += 60f;
        _ui.Label(_ui.Row(content, y), "Rope color", 21);
        y += 48f;
        _ui.Input(_ui.Row(content, y), _world.Building.RopeColor, "#B59D72", value =>
        {
            if (Room.RoomOptions.IsValidColor(value))
            {
                _world.Building.RopeColor = value;
            }
        }, 7);
        y += 66f;
        _ui.RowButton(_ui.Row(content, y), "Use rope tool", () =>
        {
            _world.Building.BeginSelection();
            _world.Building.Tool = HandTool.Rope;
            CloseConsole();
        });
        y += 64f;
        _ui.RowButton(_ui.Row(content, y), "Delete aimed ragdoll", () =>
            _world.Submit(_world.Message(Network.SandboxKind.CorpseDelete) with
            {
                Id = _aimedCorpse
            })).interactable = _world.IsAdmin && _aimedCorpse >= 1000000;
        y += 60f;
        _ui.RowButton(_ui.Row(content, y), "Clear dead ragdolls", () =>
            _world.Submit(_world.Message(Network.SandboxKind.CorpseClear))).interactable = _world.IsAdmin;
        y += 60f;
        _ui.Label(
            _ui.Row(content, y, 76f),
            "Clear removes dead ragdolls for everyone in either sync mode. Living and knocked-down characters are preserved.",
            20);
        _ui.Height(content, y + 86f);
    }
}
