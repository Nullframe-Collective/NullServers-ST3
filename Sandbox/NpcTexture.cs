using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Customization;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed class NpcTexture : IDisposable
{
    private sealed record Surface(Renderer Renderer, MaterialPropertyBlock Original);

    private readonly GameObject _root;
    private readonly SkinTextures _cache;
    private readonly Surface[] _surfaces;
    private string _url;
    private Texture2D _applied;

    internal GameObject Root => _root;

    internal NpcTexture(GameObject root, SkinTextures cache)
    {
        _root = root;
        _cache = cache;
        _surfaces = root.GetComponentsInChildren<Renderer>(true)
            .Where(renderer => renderer.TryCast<MeshRenderer>() || renderer.TryCast<SkinnedMeshRenderer>())
            .Where(renderer => !renderer.GetComponentInParent(Il2CppType.Of<WeaponManager>()) &&
                !renderer.GetComponentInParent(Il2CppType.Of<WeaponScript>()) && !renderer.GetComponentInParent(Il2CppType.Of<Camera>()))
            .Select(renderer =>
            {
                MaterialPropertyBlock original = new();
                renderer.GetPropertyBlock(original);
                return new Surface(renderer, original);
            }).ToArray();
    }

    internal void Set(string url)
    {
        if (_url == url)
        {
            return;
        }

        Restore();
        _url = url;
        Update();
    }

    internal void Update()
    {
        if (!_root || string.IsNullOrEmpty(_url))
        {
            return;
        }

        Texture2D image = _cache.Get(_url);
        if (!image || image == _applied)
        {
            return;
        }

        foreach (Surface surface in _surfaces)
        {
            if (!surface.Renderer)
            {
                continue;
            }

            MaterialPropertyBlock block = new();
            surface.Renderer.GetPropertyBlock(block);
            block.SetTexture("_MainTex", image);
            block.SetTexture("_BaseMap", image);
            block.SetTexture("_TopMainTex", image);
            block.SetColor("_Color", Color.white);
            block.SetColor("_BaseColor", Color.white);
            surface.Renderer.SetPropertyBlock(block);
        }

        _applied = image;
    }

    private void Restore()
    {
        foreach (Surface surface in _surfaces)
        {
            if (!surface.Renderer
                || !_root
                || surface.Renderer.transform != _root.transform
                    && !surface.Renderer.transform.IsChildOf(_root.transform))
            {
                continue;
            }

            surface.Renderer.SetPropertyBlock(surface.Original);
        }

        _applied = null;
    }

    public void Dispose()
    {
        Restore();
        _url = null;
    }
}
