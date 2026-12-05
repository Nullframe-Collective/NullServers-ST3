using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Players;

internal static class PlayerInitialization
{
    internal static bool BeforeAwake(PlayerNetworkController player)
    {
        GameObject network = GameObject.FindWithTag("Network");
        if (network && network.scene == player.gameObject.scene && network.GetComponent<RoomMultiplayerMenu>())
        {
            return true;
        }

        player.NetworkInitialize___Early();
        player.RoomMenu = FindRoom(player);
        player.Theatre = player.GetComponent<TheatreSync>();
        player.NetworkInitialize___Late();
        return false;
    }

    internal static bool BeforeUpdate(PlayerNetworkController player)
    {
        if (player.RoomMenu)
        {
            return true;
        }

        player.RoomMenu = FindRoom(player);
        return player.RoomMenu;
    }

    private static RoomMultiplayerMenu FindRoom(PlayerNetworkController player) => Object.FindObjectsOfType<RoomMultiplayerMenu>(true)
        .FirstOrDefault(room => room && room.gameObject.scene == player.gameObject.scene);
}
