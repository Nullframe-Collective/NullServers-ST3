namespace NullServers.Players;

internal enum PlayerNameVisibility
{
    Native,
    Hidden,
    Name,
    Marker
}

internal static class NameVisibility
{
    internal static PlayerNameVisibility Evaluate(string mode, string localTeam, string targetTeam, bool revealAll)
    {
        if (revealAll)
        {
            return PlayerNameVisibility.Name;
        }

        if (mode == "DM")
        {
            return PlayerNameVisibility.Hidden;
        }

        if (mode is not ("TDM" or "VS" or "INF"))
        {
            return PlayerNameVisibility.Native;
        }

        if (string.IsNullOrEmpty(localTeam) || string.IsNullOrEmpty(targetTeam))
        {
            return PlayerNameVisibility.Hidden;
        }

        if (localTeam == targetTeam)
        {
            return PlayerNameVisibility.Name;
        }

        return mode == "INF" ? PlayerNameVisibility.Marker : PlayerNameVisibility.Hidden;
    }
}

