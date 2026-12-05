using Il2CppInterop.Runtime;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed class PropLight
{
    private readonly GameObject _root;
    private Light _light;

    internal PropLight(GameObject root) => _root = root;

    internal void Apply(BuildingObject state)
    {
        PropLightSettings settings = state.Light;
        if (settings?.Enabled != true || !state.Effects)
        {
            if (_light)
            {
                _light.enabled = false;
            }

            return;
        }

        if (!_light)
        {
            GameObject source = new("NullFramePropLight");
            source.transform.SetParent(_root.transform, false);
            _light = source.AddComponent(Il2CppType.Of<Light>()).Cast<Light>();
            _light.shadows = LightShadows.None;
            _light.renderMode = LightRenderMode.ForcePixel;
        }

        _light.type = settings.Mode == 2 ? LightType.Spot : LightType.Point;
        _light.intensity = settings.Intensity;
        _light.range = settings.Range;
        _light.spotAngle = settings.Angle;
        ColorUtility.TryParseHtmlString(settings.Color, out Color color);
        _light.color = color;
        _light.transform.localRotation = Quaternion.Euler(SandboxWorld.Vector(settings.Direction ?? new Point3(
            0f,
            0f,
            0f)));
        _light.enabled = true;
    }
}
