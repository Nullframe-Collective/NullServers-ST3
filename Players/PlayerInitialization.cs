using Il2Cpp;
using UnityEngine;
using UnityEngine.SceneManagement;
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

    private static RoomMultiplayerMenu _room;
    private static int _searchedFrame = -1;

    // Every player without a room menu asks for it each frame; one scene-wide search per frame serves them all,
    // and a found menu is reused until it is destroyed.
    private static RoomMultiplayerMenu FindRoom(PlayerNetworkController player)
    {
        Scene scene = player.gameObject.scene;
        if (_room && _room.gameObject.scene == scene)
        {
            return _room;
        }

        if (_searchedFrame == Time.frameCount)
        {
            return null;
        }

        _searchedFrame = Time.frameCount;
        RoomMultiplayerMenu room = Object.FindObjectsOfType<RoomMultiplayerMenu>(true)
            .FirstOrDefault(candidate => candidate && candidate.gameObject.scene == scene);
        if (room)
        {
            _room = room;
        }

        return room;
    }
}
