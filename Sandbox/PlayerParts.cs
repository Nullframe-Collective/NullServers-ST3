using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed class PlayerParts
{
    private sealed record Binding(float ScanAt, Dictionary<ModelPart, Transform> Bones);

    private readonly Dictionary<IntPtr, Binding> _bindings = new();
    private readonly Dictionary<IntPtr, (Transform Bone, Vector3 Scale)> _original = new();

    internal void Apply(PlayerNetworkController player, ModelParts parts)
    {
        if (!player || parts == null && !_bindings.ContainsKey(player.Pointer))
        {
            return;
        }

        if (!_bindings.TryGetValue(player.Pointer, out var binding) || Time.unscaledTime >= binding.ScanAt)
        {
            SyncCustomization model = player.GetComponentInChildren(
                Il2CppType.Of<SyncCustomization>(),
                true)?.Cast<SyncCustomization>();
            Transform rig = player.Model;
            if (!rig)
            {
                return;
            }

            Transform[] bones = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .SelectMany(renderer => renderer.bones)
                .Where(bone => bone)
                .DistinctBy(bone => bone.Pointer)
                .ToArray();
            Dictionary<ModelPart, Transform> nodes = new();

            foreach (ModelPart part in Enum.GetValues<ModelPart>())
            {
                Transform node = Find(bones, part);
                if (!node && part == ModelPart.Head)
                {
                    node = model?.Head?.transform;
                }

                if (node)
                {
                    nodes[part] = node;
                }
            }

            binding = new Binding(Time.unscaledTime + 1f, nodes);
            _bindings[player.Pointer] = binding;
        }

        foreach (var pair in binding.Bones)
        {
            ModelPart part = pair.Key;
            Transform node = pair.Value;
            if (!node)
            {
                continue;
            }

            if (!_original.TryGetValue(node.Pointer, out var original))
            {
                original = (node, node.localScale);
                _original[node.Pointer] = original;
            }

            Point3 value = parts?.Get(part) ?? new Point3(1f, 1f, 1f);
            node.localScale = Vector3.Scale(original.Scale, new Vector3(value.X, value.Y, value.Z));
        }
    }

    private static Transform Find(Transform[] bones, ModelPart part)
    {
        string[] names = part switch
        {
            ModelPart.Head => new[] { "head", "bip001head", "mixamorighead" },
            ModelPart.Torso => new[] { "spine2", "bip001spine2", "chest", "mixamorigspine2", "spine" },
            ModelPart.LeftArm => new[] { "bip001lupperarm", "leftupperarm", "mixamorigleftarm", "upperarml", "upperl" },
            ModelPart.RightArm => new[] { "bip001rupperarm", "rightupperarm", "mixamorigrightarm", "upperarmr", "upperr" },
            ModelPart.LeftLeg => new[] { "bip001lthigh", "leftupperleg", "mixamorigleftupleg", "thighl" },
            ModelPart.RightLeg => new[] { "bip001rthigh", "rightupperleg", "mixamorigrightupleg", "thighr" },
            _ => Array.Empty<string>()
        };
        foreach (string name in names)
        {
            Transform bone = bones.FirstOrDefault(value => string.Concat(value.name.Where(char.IsLetterOrDigit)).Equals(
                name,
                StringComparison.OrdinalIgnoreCase));
            if (bone)
            {
                return bone;
            }
        }

        return null;
    }

    internal void Clear()
    {
        foreach (var value in _original.Values)
        {
            if (value.Bone)
            {
                value.Bone.localScale = value.Scale;
            }
        }

        _original.Clear();
        _bindings.Clear();
    }
}
