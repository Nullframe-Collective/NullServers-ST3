using Il2Cpp;
using Il2CppFishNet.Object;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace NullServers.Room;

internal static class WorldGeometryFilter
{
    internal sealed class Scan
    {
        private readonly Dictionary<IntPtr, bool> _allowed = new();
        private readonly Dictionary<IntPtr, (int Count, Bounds Bounds)> _visual = new();

        internal bool Allowed(Transform node)
        {
            if (!node)
            {
                return false;
            }

            if (_allowed.TryGetValue(node.Pointer, out bool allowed))
            {
                return allowed;
            }

            Transform parent = node.parent;
            allowed = parent && Allowed(parent) || WorldGeometryFilter.Allowed(node);
            _allowed[node.Pointer] = allowed;
            return allowed;
        }

        internal int VisualBounds(Transform node, out Bounds bounds)
        {
            if (!_visual.TryGetValue(node.Pointer, out var visual))
            {
                Renderer[] renderers = node.GetComponentsInChildren<Renderer>(true)
                    .Where(renderer => renderer.enabled).Take(9).ToArray();
                bounds = renderers.Length is > 0 and <= 8 ? renderers[0].bounds : default;

                if (renderers.Length <= 8)
                {
                    foreach (Renderer renderer in renderers)
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }

                visual = (renderers.Length, bounds);
                _visual[node.Pointer] = visual;
            }

            bounds = visual.Bounds;
            return visual.Count;
        }
    }

    internal static bool Allowed(Transform node)
    {
        if (!node)
        {
            return false;
        }

        for (Transform parent = node; parent; parent = parent.parent)
        {
            if (Temporary(parent))
            {
                return false;
            }
        }

        if (Parent<NetworkObject>(node) || Parent<Canvas>(node) || Parent<Camera>(node) ||
            Parent<FPScontroller>(node) || Parent<RagdollController>(node) || Parent<CharacterCustomization>(node) ||
            Parent<SyncCustomization>(node) || Parent<Animator>(node) || Parent<Animation>(node) ||
            Parent<Rigidbody>(node) || Parent<CharacterController>(node) || Parent<SkinnedMeshRenderer>(node))
        {
            return false;
        }

        if (node.GetComponentsInChildren<Transform>(true).Any(Temporary))
        {
            return false;
        }

        return !Children<NetworkObject>(node) && !Children<Camera>(node) && !Children<Canvas>(node) &&
            !Children<Rigidbody>(node) && !Children<CharacterController>(node) && !Children<SkinnedMeshRenderer>(node) &&
            !Children<CharacterCustomization>(node) && !Children<SyncCustomization>(node) &&
            !Children<FPScontroller>(node) && !Children<RagdollController>(node) &&
            !Children<Animator>(node) && !Children<Animation>(node);
    }

    private static bool Temporary(Transform node) =>
        (node.gameObject.hideFlags & HideFlags.DontSave) != 0 ||
        (node.name.StartsWith("NullFrame", StringComparison.Ordinal)
            || node.name.StartsWith(
                "Build_",
                StringComparison.Ordinal)) || node.name is "BuildGhost" or "BuildSelection";

    private static bool Parent<T>(Transform node) where T : Component =>
        node.GetComponentInParent(Il2CppType.Of<T>(), true);

    private static bool Children<T>(Transform node) where T : Component =>
        node.GetComponentsInChildren(Il2CppType.Of<T>(), true).Length > 0;
}
