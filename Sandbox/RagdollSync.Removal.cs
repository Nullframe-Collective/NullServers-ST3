using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Network;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed partial class RagdollSync
{
    internal void DeleteAimed()
    {
        if (!_world.IsAdmin)
        {
            _world.SetStatus("Only the host and administrators can remove ragdolls.");
            return;
        }

        if (!Enabled)
        {
            _world.SetStatus("Enable Sync ragdolls for targeted removal. Clear dead ragdolls works in either mode.");
            return;
        }

        int id = AimedCorpse(Camera.main);
        if (id >= 1000000)
        {
            _world.Submit(_world.Message(SandboxKind.CorpseDelete) with
            {
                Id = id
            });
            return;
        }

        _world.SetStatus("Aim directly at a dead ragdoll. Living characters cannot be removed with this tool.");
    }

    internal int AimedCorpse(Camera camera)
    {
        if (!Enabled || !camera)
        {
            return 0;
        }

        Ray ray = new(camera.transform.position, camera.transform.forward);
        foreach (RaycastHit hit in Physics.RaycastAll(
            ray,
            40f,
            ~((1 << 9) | (1 << 5)),
            QueryTriggerInteraction.Ignore).OrderBy(hit => hit.distance))
        {
            if (Pick(hit, out int id, out _) && _bodies.TryGetValue(id, out var body) && !body.Definition.Living)
            {
                return id;
            }

            PlayerNetworkController self = hit.transform.GetComponentInParent(Il2CppType.Of<PlayerNetworkController>())?.Cast<PlayerNetworkController>();
            if (self && self.IsOwner)
            {
                continue;
            }

            break;
        }

        return 0;
    }

    internal string RequestRemoval(int sender, SandboxMessage message)
    {
        if (!_world.Administrator(sender))
        {
            return "Only the host and administrators can remove ragdolls.";
        }

        if (message.Kind == SandboxKind.CorpseClear)
        {
            ClearCorpses();
            _world.Send(_world.Message(SandboxKind.CorpseClear));
        }
        else
        {
            if (!Enabled || !_bodies.TryGetValue(message.Id, out var body) || body.Definition.Living)
            {
                return "Select a dead synchronized ragdoll.";
            }

            if (body.Root)
            {
                body.Root.SetActive(false);
            }

            Remove(message.Id);
            _world.Send(_world.Message(SandboxKind.RemoveRagdoll) with
            {
                Id = message.Id
            });
        }

        if (sender == _world.LocalId)
        {
            ToolSounds.Play(HandTool.RemoveRagdoll);
        }

        _world.Send(_world.Message(SandboxKind.ToolFeedback) with
        {
            Id = sender,
            Sequence = (int)HandTool.RemoveRagdoll
        });
        return null;
    }

    internal void ClearCorpses()
    {
        var protectedRoots = _bodies.Values.Where(body => body.Definition.Living
            && body.Root).Select(body => body.Root.transform).ToArray();
        Dictionary<IntPtr, GameObject> roots = new();

        foreach (RagdollController controller in Object.FindObjectsOfType<RagdollController>())
        {
            roots[controller.gameObject.Pointer] = controller.gameObject;
        }

        foreach (CharacterJoint joint in Object.FindObjectsOfType<CharacterJoint>())
        {
            GameObject root = joint.transform.root.gameObject;
            if (root.name.Contains("rag", StringComparison.OrdinalIgnoreCase))
            {
                roots[root.Pointer] = root;
            }
        }

        foreach (var pair in _bodies.Where(pair => !pair.Value.Definition.Living).ToArray())
        {
            if (pair.Value.Root)
            {
                roots[pair.Value.Root.Pointer] = pair.Value.Root;
            }

            Remove(pair.Key);
        }

        foreach (GameObject root in roots.Values)
        {
            if (!root || protectedRoots.Any(parent => root.transform == parent
                || root.transform.IsChildOf(parent)) || root.GetComponentInParent(Il2CppType.Of<PlayerNetworkController>()) ||
                root.GetComponentInParent(Il2CppType.Of<PlayerMonster>()) || root.GetComponentInParent(Il2CppType.Of<Bot>()) ||
                root.GetComponentInParent(Il2CppType.Of<BossBot>()) || root.GetComponentInParent(Il2CppType.Of<CustardBot>()))
            {
                continue;
            }

            _bound.Remove(root.Pointer);
            _local.Remove(root.Pointer);
            _players.Remove(root.Pointer);
            _nativeVisuals.Remove(root.Pointer);
            if (_rigs.Remove(root.Pointer, out var rig))
            {
                rig.Dispose();
            }

            root.SetActive(false);
            Object.Destroy(root);
        }
    }
}
