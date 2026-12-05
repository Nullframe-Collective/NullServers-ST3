namespace NullServers.UI;

internal static class PrivateRelayMenu
{
    internal static bool Enabled => NullRelay.Client.Core.Enabled;

    internal static void Update() => AccountMenu.Update();
}
