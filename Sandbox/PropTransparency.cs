using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace NullServers.Sandbox;

internal static class PropTransparency
{
    internal sealed record State(
        int Queue,
        float Mode,
        float Source,
        float Destination,
        float Depth,
        string[] Keywords);

    private static float Value(
        Material material,
        string name) => material.HasProperty(name) ? material.GetFloat(name) : 0f;

    internal static State Capture(Material material) => new(material.renderQueue, Value(material, "_Mode"),
        Value(
            material,
            "_SrcBlend"), Value(material, "_DstBlend"), Value(material, "_ZWrite"), material.shaderKeywords.ToArray());

    internal static void Restore(Material material, State state)
    {
        material.renderQueue = state.Queue;
        material.shaderKeywords = new Il2CppStringArray(state.Keywords);

        foreach (var value in new[] { ("_Mode", state.Mode), ("_SrcBlend", state.Source), ("_DstBlend", state.Destination), ("_ZWrite", state.Depth) })
        {
            if (material.HasProperty(value.Item1))
            {
                material.SetFloat(value.Item1, value.Item2);
            }
        }
    }

    internal static void Apply(Material material, float opacity)
    {
        if (opacity >= 1f)
        {
            return;
        }

        if (!material.HasProperty("_SrcBlend") || !material.HasProperty("_DstBlend"))
        {
            Shader shader = Shader.Find("Unlit/Transparent") ?? Shader.Find("Sprites/Default");
            if (shader)
            {
                Texture texture = material.mainTexture;
                Color color = material.color;
                material.shader = shader;
                material.mainTexture = texture;
                material.color = color;
            }
        }

        foreach (var value in new[] { ("_Mode", 2f), ("_SrcBlend", (float)BlendMode.SrcAlpha), ("_DstBlend", (float)BlendMode.OneMinusSrcAlpha), ("_ZWrite", 0f) })
        {
            if (material.HasProperty(value.Item1))
            {
                material.SetFloat(value.Item1, value.Item2);
            }
        }

        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.renderQueue = (int)RenderQueue.Transparent;
        Color tint = material.color;
        tint.a = opacity;
        material.color = tint;
    }
}
