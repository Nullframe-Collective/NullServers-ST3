using MelonLoader;

namespace NullServers;

internal static class DebugLog
{
#if DEBUG
    internal static bool Enabled => true;
#else
    internal static bool Enabled => MelonDebug.IsEnabled();

#endif

    internal static void Debug(this MelonLogger.Instance logger, string message)
    {
        if (Enabled)
        {
            logger.Msg(message);
        }
    }
}
