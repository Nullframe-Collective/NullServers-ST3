using UnityEngine;

namespace NullServers.Room;

internal sealed class ColorSky : IDisposable
{
    private Material _material;
    private readonly List<Texture2D> _faces = new();
    private (int Mode, string Top, string Bottom) _palette;

    internal Material Update(RenderOptions options, double time)
    {
        if (options.SkyMode == 0)
        {
            return null;
        }

        var palette = (options.SkyMode, options.SkyColor, options.SkyColor2);

        if (!_material || palette != _palette)
        {
            Dispose();
            Shader shader = Shader.Find("Skybox/6 Sided");
            if (!shader)
            {
                return null;
            }

            _material = new Material(shader);
            _palette = palette;
            ColorUtility.TryParseHtmlString(options.SkyColor, out Color top);
            ColorUtility.TryParseHtmlString(options.SkyColor2, out Color bottom);
            string[] names = { "_FrontTex", "_BackTex", "_LeftTex", "_RightTex", "_UpTex", "_DownTex" };

            for (int face = 0; face < 6; face++)
            {
                Texture2D texture = new(16, 16, TextureFormat.RGBA32, false);
                texture.wrapMode = TextureWrapMode.Clamp;

                for (int y = 0; y < 16; y++)
                {
                    float height = face switch
                    {
                        4 => 1f,
                        5 => 0f,
                        _ => y / 15f
                    };
                    Color color = options.SkyMode == 3 ? Color.Lerp(bottom, top, height) : Color.white;

                    for (int x = 0; x < 16; x++)
                    {
                        texture.SetPixel(x, y, color);
                    }
                }

                texture.Apply();
                _faces.Add(texture);
                _material.SetTexture(names[face], texture);
            }
        }

        var sample = ColorAnimation.Sample(options.SkyMode == 2
            ? 1
            : 0, options.SkyColor, options.SkyColor2, options.SkySpeed, time);
        Color tint = options.SkyMode == 3 ? Color.white : new Color(sample.R, sample.G, sample.B);
        _material.SetColor("_Tint", tint * 0.5f);
        _material.SetFloat("_Exposure", options.Exposure);
        return _material;
    }

    public void Dispose()
    {
        if (_material)
        {
            UnityEngine.Object.Destroy(_material);
        }

        _material = null;
        foreach (Texture2D face in _faces)
        {
            if (face)
            {
                UnityEngine.Object.Destroy(face);
            }
        }

        _faces.Clear();
    }
}
