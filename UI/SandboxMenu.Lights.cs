using System.Globalization;
using NullServers.Network;
using UnityEngine;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private float LightEditor(RectTransform content, BuildingObject draft, float y)
    {
        PropLightSettings light = (_world.Building.FirstSelected ?? draft).Light ?? new();
        _ui.Label(_ui.Row(content, y), "PROP LIGHT", 23).fontStyle = FontStyle.Bold;
        y += 54f;
        RectTransform modes = _ui.Row(content, y);
        Text mode = _ui.Label(
            _ui.Row(content, y + 58f),
            "Mode: " + new[] { "Off", "Point (all directions)", "Spot (beam)" }[light.Mode],
            21);

        for (int i = 0; i < 3; i++)
        {
            int selected = i;
            _ui.RowButton(modes, new[] { "Off", "Point", "Spot" }[i], () =>
            {
                light = light with
                {
                    Mode = selected
                };
                mode.text = "Mode: " + new[] { "Off", "Point (all directions)", "Spot (beam)" }[selected];
            }, i / 3f, (i + 1) / 3f - 0.01f);
        }

        y += 108f;
        InputField intensity = LightNumber(content, y, "Brightness", light.Intensity);
        y += 60f;
        InputField range = LightNumber(content, y, "Range (m)", light.Range);
        y += 60f;
        InputField angle = LightNumber(content, y, "Beam angle", light.Angle);
        y += 60f;
        RectTransform color = _ui.Row(content, y);
        GameUi.Area(_ui.Label(color, "Light color", 21).rectTransform, 0f, 0f, 0.35f, 1f);
        InputField tint = _ui.Field(color, 0.36f, 1f, light.Color, "#FFFFFF", value =>
        {
            if (Room.RoomOptions.IsValidColor(value))
            {
                light = light with
                {
                    Color = value
                };
            }
        }, 7);
        y += 60f;
        Point3 direction = light.Direction ?? new Point3(0f, 0f, 0f);
        RectTransform row = _ui.Row(content, y);
        GameUi.Area(_ui.Label(row, "Beam rotation", 21).rectTransform, 0f, 0f, 0.29f, 1f);
        InputField[] axes = new InputField[3];
        float[] values = [direction.X, direction.Y, direction.Z];

        for (int i = 0; i < 3; i++)
        {
            axes[i] = _ui.Field(
                row,
                0.3f + i * 0.235f,
                0.525f + i * 0.235f,
                values[i].ToString("G", CultureInfo.InvariantCulture),
                "XYZ"[i].ToString());
        }

        y += 64f;
        _ui.RowButton(_ui.Row(content, y), "Apply light to selection", () =>
        {
            if (!Room.RoomOptions.IsValidColor(tint.text) || !Number(intensity.text, out float brightness) ||
                !Number(
                    range.text,
                    out float distance) || !Number(
                        angle.text,
                        out float cone) || axes.Any(field => !Number(field.text, out _)))
            {
                _world.SetStatus("Enter valid light values and color.");
                return;
            }

            float[] angles = axes.Select(field => float.Parse(
                field.text.Replace(',', '.'),
                CultureInfo.InvariantCulture)).ToArray();
            PropLightSettings value = light with
            {
                Color = tint.text,
                Intensity = brightness,
                Range = distance,
                Angle = cone,
                Direction = new Point3(angles[0], angles[1], angles[2])
            };
            if (!value.Valid)
            {
                _world.SetStatus("Light values are outside the supported range.");
                return;
            }

            _world.Building.ApplySelected(item => item with { Light = value });
        });
        return y + 78f;
    }

    private InputField LightNumber(RectTransform content, float y, string title, float value)
    {
        RectTransform row = _ui.Row(content, y);
        GameUi.Area(_ui.Label(row, title, 21).rectTransform, 0f, 0f, 0.35f, 1f);
        return _ui.Field(row, 0.36f, 1f, value.ToString("G", CultureInfo.InvariantCulture), "");
    }
}
