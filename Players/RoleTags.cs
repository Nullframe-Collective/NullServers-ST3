using NullRelay.Client;

namespace NullServers.Players;

internal static class RoleTags
{
    internal static string Prefix(int clientId)
    {
        return UI.PrivateRelayMenu.Enabled ? PlayerHandshake.TagMarkup(PlayerHandshake.RoleOf(clientId)) : "";
    }

    internal static string OutlinePrefix(int clientId)
    {
        return UI.PrivateRelayMenu.Enabled ? PlayerHandshake.TagOutline(PlayerHandshake.RoleOf(clientId)) : "";
    }

    internal static bool HasRoomSettings(int clientId)
    {
        return UI.PrivateRelayMenu.Enabled && PlayerHandshake.RoleOf(clientId)?.RoomSettings == true;
    }

    internal static bool IsRoomHost(int clientId)
    {
        return UI.PrivateRelayMenu.Enabled && PlayerHandshake.RoleOf(clientId)?.RoomHost == true;
    }

    internal static bool IsRoomImmune(int clientId)
    {
        return UI.PrivateRelayMenu.Enabled && PlayerHandshake.RoleOf(clientId)?.RoomImmune == true;
    }
}
