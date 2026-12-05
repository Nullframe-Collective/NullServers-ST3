using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed class RagdollRig : IDisposable
{
    private sealed record Bone(Transform Source, Transform Target, Matrix4x4 Matrix);

    private sealed record Surface(Renderer Renderer, Material[] Materials);

    private readonly List<Mesh> _meshes = new();
    private readonly List<Surface> _surfaces = new();

    internal GameObject Root { get; }

    private RagdollRig(GameObject root) => Root = root;

    internal static RagdollRig Bind(GameObject root, Transform visual)
    {
        RagdollRig rig = new(root);
        if (!root || !visual || root.transform == visual)
        {
            return rig;
        }

        Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true).ToArray();
        if (bodies.Length == 0)
        {
            return rig;
        }

        Transform[] targets = root.GetComponentsInChildren<Transform>(true)
            .Where(node => node != visual && !node.IsChildOf(visual)).ToArray();
        var names = targets.GroupBy(node => node.name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        Renderer[] surfaces = visual.GetComponentsInChildren<Renderer>(true).ToArray();
        SkinnedMeshRenderer[] renderers = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToArray();
        Bone[] bones = renderers.SelectMany(renderer => renderer.bones.Append(renderer.rootBone)).Where(node => node)
            .DistinctBy(node => node.Pointer).Select(source =>
            {
                Transform target = names.TryGetValue(source.name, out var candidates) ?
                    candidates.OrderBy(node => (node.position - source.position).sqrMagnitude).First() :
                    bodies.OrderBy(body => (body.position - source.position).sqrMagnitude).First().transform;
                return new Bone(source, target, source.localToWorldMatrix);
            }).ToArray();
        var bindings = bones.ToDictionary(bone => bone.Source.Pointer);

        foreach (SkinnedMeshRenderer renderer in renderers)
        {
            if (!renderer.sharedMesh)
            {
                continue;
            }

            Transform[] source = renderer.bones.ToArray();
            Matrix4x4[] poses = renderer.sharedMesh.bindposes.ToArray();
            if (source.Length == 0 || source.Length != poses.Length)
            {
                continue;
            }

            for (int index = 0; index < source.Length; index++)
            {
                if (!source[index] || !bindings.TryGetValue(source[index].Pointer, out var bone))
                {
                    continue;
                }

                poses[index] = bone.Target.worldToLocalMatrix * bone.Matrix * poses[index];
                source[index] = bone.Target;
            }

            Mesh mesh = Object.Instantiate(renderer.sharedMesh);
            mesh.name = "NullFrameRagdollMesh";
            mesh.bindposes = poses;
            rig._meshes.Add(mesh);
            renderer.sharedMesh = mesh;
            renderer.bones = new Il2CppReferenceArray<Transform>(source);

            if (renderer.rootBone && bindings.TryGetValue(renderer.rootBone.Pointer, out var rootBone))
            {
                renderer.rootBone = rootBone.Target;
            }

            renderer.updateWhenOffscreen = true;
        }

        foreach (Bone bone in bones)
        {
            if (bone.Source == bone.Target || bone.Target.IsChildOf(bone.Source))
            {
                continue;
            }

            bone.Source.SetParent(bone.Target, true);
        }

        foreach (Renderer renderer in surfaces)
        {
            Material[] materials = renderer.sharedMaterials.Select(material => material
                ? new Material(material)
                : null).ToArray();
            renderer.sharedMaterials = new Il2CppReferenceArray<Material>(materials);
            rig._surfaces.Add(new Surface(renderer, materials));
        }

        return rig;
    }

    internal void Update()
    {
        foreach (Surface surface in _surfaces)
        {
            if (!surface.Renderer)
            {
                continue;
            }

            var assigned = surface.Renderer.sharedMaterials;
            if (assigned.Length == surface.Materials.Length && assigned.Select((
                material,
                index) => material == surface.Materials[index]).All(value => value))
            {
                continue;
            }

            surface.Renderer.sharedMaterials = new Il2CppReferenceArray<Material>(surface.Materials);
        }
    }

    public void Dispose()
    {
        foreach (Mesh mesh in _meshes)
        {
            if (mesh)
            {
                Object.Destroy(mesh);
            }
        }

        foreach (Material material in _surfaces.SelectMany(surface => surface.Materials))
        {
            if (material)
            {
                Object.Destroy(material);
            }
        }

        _meshes.Clear();
        _surfaces.Clear();
    }
}
