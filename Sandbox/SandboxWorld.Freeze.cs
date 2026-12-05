using Il2Cpp;
using Il2CppFishNet.Object;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed partial class SandboxWorld
{
    private readonly Dictionary<int, Point3> _lastPositions = new();

    internal bool IsFrozen(int id)
    {
        if (!Active || id < 0 || !Effects(id).Frozen)
        {
            return false;
        }

        if (!IsHost || id == LocalId)
        {
            return true;
        }

        return _control.Manager.ServerManager.Clients.TryGetValue(id, out var connection) &&
            connection.IsValid && _peers.GetValueOrDefault(id) == connection.Pointer;
    }

    internal static bool Frozen(int id) => _instance?.IsFrozen(id) == true;

    internal static bool AllowsFrozenRpc(int sender, NetworkBehaviour behaviour, uint method)
    {
        if (!Frozen(sender))
        {
            return true;
        }

        if (behaviour.TryCast<MultiplayerChat>())
        {
            return true;
        }

        if (behaviour.TryCast<RoomMultiplayerMenu>())
        {
            return method is 2 or 4;
        }

        if (!behaviour.OwnerMatches(_instance._control.Manager.ServerManager.Clients[sender]))
        {
            return false;
        }

        return behaviour.TryCast<SyncCustomization>() ||
            method == 1 && (behaviour.TryCast<PlayerNetworkController>() || behaviour.TryCast<PlayerMonster>());
    }

    private PlayerEffects PrepareFreeze(PlayerEffects effects)
    {
        if (!effects.Frozen || effects.Id < 0)
        {
            return effects with
            {
                FreezePosition = null
            };
        }

        Point3 point = Effects(effects.Id).FreezePosition ?? effects.FreezePosition;
        PlayerNetworkController avatar = Avatar(effects.Id);
        point ??= avatar ? Point(avatar.transform.position) : _lastPositions.GetValueOrDefault(effects.Id);
        if (point?.Valid() != true)
        {
            return effects with
            {
                FreezePosition = null
            };
        }

        if (Effects(effects.Id).FreezePosition == null)
        {
            Hands.Disconnect(effects.Id);
        }

        return effects with
        {
            FreezePosition = point
        };
    }

    private Point3 FreezePoint(int id, Vector3 fallback)
    {
        PlayerEffects effects = Effects(id);
        if (effects.FreezePosition != null)
        {
            return effects.FreezePosition;
        }

        if (!IsHost)
        {
            return null;
        }

        Point3 point = _lastPositions.GetValueOrDefault(id) ?? Point(fallback);
        if (!point.Valid())
        {
            return null;
        }

        PublishEffects(effects with
        {
            FreezePosition = point
        });
        return Effects(id).FreezePosition;
    }

    internal static void ClampFrozenSpawn(int id, ref Vector3 position)
    {
        SandboxWorld world = _instance;
        if (world?.IsHost != true || !world.IsFrozen(id))
        {
            return;
        }

        Point3 point = world.FreezePoint(id, position);
        if (point != null)
        {
            position = Vector(point);
        }
    }

    internal static void ClampFrozenPlayerState(PlayerNetworkController player, ref Vector3 position)
    {
        SandboxWorld world = _instance;
        if (world?.IsHost != true || !player.IsServerInitialized || !world.IsFrozen(player.OwnerId))
        {
            return;
        }

        Point3 point = world.FreezePoint(player.OwnerId, player.transform.position);
        if (point != null)
        {
            position = Vector(point);
            player.TargetPosition = position;
            player.transform.position = position;
        }
    }

    internal static void ClampFrozenMonsterState(PlayerMonster player, ref Vector3 position)
    {
        SandboxWorld world = _instance;
        if (world?.IsHost != true || !player.IsServerInitialized || !world.IsFrozen(player.OwnerId))
        {
            return;
        }

        Point3 point = world.FreezePoint(player.OwnerId, player.transform.position);
        if (point != null)
        {
            position = Vector(point);
            player.TargetPosition = position;
            player.transform.position = position;
        }
    }

    internal static void AfterFrozenPlayerUpdate(PlayerNetworkController player)
    {
        SandboxWorld world = _instance;
        if (world?.Active != true
            || !player
            || !(player.IsClientInitialized || player.IsServerInitialized)
            || player.OwnerId < 0)
        {
            return;
        }

        if (!world.IsFrozen(player.OwnerId))
        {
            if (world.IsHost)
            {
                Point3 point = Point(player.transform.position);
                if (point.Valid())
                {
                    world._lastPositions[player.OwnerId] = point;
                }
            }

            return;
        }

        Point3 frozen = world.FreezePoint(player.OwnerId, player.transform.position);
        if (frozen != null)
        {
            player.TargetPosition = Vector(frozen);
            player.transform.position = Vector(frozen);
        }
    }

    internal static void AfterFrozenMonsterUpdate(PlayerMonster player)
    {
        SandboxWorld world = _instance;
        if (world?.Active != true
            || !player
            || !(player.IsClientInitialized || player.IsServerInitialized)
            || player.OwnerId < 0)
        {
            return;
        }

        if (!world.IsFrozen(player.OwnerId))
        {
            if (world.IsHost)
            {
                Point3 point = Point(player.transform.position);
                if (point.Valid())
                {
                    world._lastPositions[player.OwnerId] = point;
                }
            }

            return;
        }

        Point3 frozen = world.FreezePoint(player.OwnerId, player.transform.position);
        if (frozen != null)
        {
            player.TargetPosition = Vector(frozen);
            player.transform.position = Vector(frozen);
        }
    }

    private void HoldLocalFreeze()
    {
        if (!_movement || !IsFrozen(LocalId))
        {
            return;
        }

        _launch = Vector3.zero;
        _selfFlight = false;

        if (_movement.Movement != null)
        {
            _movement.Movement.velocity = Vector3.zero;
        }

        Point3 point = Effects(LocalId).FreezePosition;
        if (point == null)
        {
            return;
        }

        Vector3 position = Vector(point);
        if ((_movement.transform.position - position).sqrMagnitude > 0f)
        {
            CharacterController controller = _movement.Controller;
            bool enabled = controller && controller.enabled;

            if (enabled)
            {
                controller.enabled = false;
            }

            _movement.transform.position = position;
            if (enabled)
            {
                controller.enabled = true;
            }
        }

        Rigidbody body = _movement.GetComponent<Rigidbody>();
        if (body && !body.isKinematic)
        {
            body.velocity = Vector3.zero;
        }
    }
}
