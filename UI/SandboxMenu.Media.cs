using NullServers.Network;
using UnityEngine;
using UnityEngine.UI;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private RawImage _mediaPreview;

    private float MediaEditor(RectTransform content, BuildingObject draft, float y)
    {
        _mediaPreview = null;
        MediaDevice kind = MediaSettings.Kind(draft.Asset);
        if (kind == MediaDevice.None)
        {
            return y;
        }

        _ui.Label(_ui.Row(content, y), kind == MediaDevice.Camera ? "CAMERA" : "MONITOR", 26);
        y += 58f;

        if (_world.Building.SelectionCount != 1 || draft.Id <= 0)
        {
            _ui.Label(_ui.Row(content, y, 60f), "Place the device, then select it on its own to configure it.", 22);
            return y + 72f;
        }

        RectTransform frame = _ui.Row(content, y, 240f);
        _mediaPreview = GameUi.Add<RawImage>(GameUi.Rect("CameraPreview", frame).gameObject);
        _mediaPreview.raycastTarget = false;
        _mediaPreview.texture = _world.Media.Preview(draft.Id);
        AspectRatioFitter fit = GameUi.Add<AspectRatioFitter>(_mediaPreview.gameObject);
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = 16f / 9f;
        y += 256f;
        MediaSettings media = draft.Media ?? new MediaSettings();

        if (kind == MediaDevice.Camera)
        {
            _ui.Label(_ui.Row(content, y), "Camera id: " + draft.Id + " · points through the lens", 23);
            y += 58f;
            MediaNumber(
                content,
                y,
                "Field of view",
                media.Fov,
                value => ChangeMedia(settings => settings with { Fov = value }));
            y += 58f;
            MediaNumber(
                content,
                y,
                "View distance (m)",
                media.Range,
                value => ChangeMedia(settings => settings with { Range = value }));
            y += 58f;
        }
        else
        {
            MediaNumber(content, y, "Camera id (0 = first)", media.Source, value =>
            {
                if (value != Mathf.Floor(value))
                {
                    _world.SetStatus("Enter a whole camera id.");
                    return;
                }

                ChangeMedia(settings => settings with { Source = (int)value });
            });
            y += 64f;

            foreach (var camera in _world.Media.Cameras)
            {
                int id = camera.Id;
                _ui.RowButton(
                    _ui.Row(content, y),
                    camera.Name,
                    () => ChangeMedia(settings => settings with { Source = id }));
                y += 56f;
            }
        }

        return y + 16f;
    }

    private void MediaNumber(RectTransform content, float y, string title, float value, Action<float> apply)
    {
        RectTransform row = _ui.Row(content, y);
        GameUi.Area(_ui.Label(row, title, 21).rectTransform, 0f, 0f, 0.45f, 1f);
        InputField field = _ui.Field(
            row,
            0.46f,
            0.7f,
            value.ToString("G", System.Globalization.CultureInfo.InvariantCulture),
            "");
        _ui.RowButton(row, "Apply", () =>
        {
            if (Number(field.text, out float number))
            {
                apply(number);
            }
        }, 0.73f);
    }

    private void ChangeMedia(Func<MediaSettings, MediaSettings> change)
    {
        BuildingObject selected = _world.Building.FirstSelected;
        if (selected == null || _world.Building.SelectionCount != 1)
        {
            return;
        }

        MediaSettings settings = change(selected.Media ?? new MediaSettings());
        if (!settings.Valid)
        {
            _world.SetStatus("Check the camera id, field of view and distance.");
            return;
        }

        _world.Building.ApplySelected(item => item with { Media = settings });
    }
}
