using System.Reflection;
using Il2Cpp;
using MelonLoader;
using Object = UnityEngine.Object;

namespace NullServers.Players;

/// <summary>
/// The game's PlayerNetworkController.Update calls GetComponent through references that can point at objects other
/// code already destroyed (a swapped player model, a removed weapon). Il2Cpp's "?." only checks the raw pointer, so
/// the call throws every frame and floods the log. When Update throws, the destroyed references are cleared so the
/// game's own null checks skip them, and the error is logged once per player instead of once per frame.
/// </summary>
internal static class PlayerUpdateGuard
{
    private static readonly PropertyInfo[] References = typeof(PlayerNetworkController)
        .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
        .Where(property => typeof(Object).IsAssignableFrom(property.PropertyType)
            && property.CanRead
            && property.CanWrite
            && property.GetIndexParameters().Length == 0
            && typeof(PlayerNetworkController).GetField("NativeFieldInfoPtr_" + property.Name,
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) != null)
        .ToArray();

    private static readonly HashSet<IntPtr> Reported = new();

    internal static Exception Handle(PlayerNetworkController player, Exception exception)
    {
        if (exception == null)
        {
            return null;
        }

        if (!player)
        {
            return null;
        }

        List<string> cleared = new();
        foreach (PropertyInfo property in References)
        {
            try
            {
                if (property.GetValue(player) is Object value && value.Pointer != IntPtr.Zero && !value)
                {
                    property.SetValue(player, null);
                    cleared.Add(property.Name);
                }
            }
            catch (Exception)
            {
                // A reference that cannot even be read is left alone; Update keeps being guarded.
            }
        }

        if (Reported.Add(player.Pointer) || cleared.Count > 0)
        {
            if (Reported.Count > 512)
            {
                Reported.Clear();
            }

            string fields = cleared.Count > 0 ? "cleared destroyed references " + string.Join(", ", cleared) : "no destroyed references found";
            MelonLogger.Warning("Player " + player.name + " Update failed (" + fields + "): "
                + exception.GetType().Name + ": " + FirstLine(exception.Message));
        }

        return null;
    }

    private static string FirstLine(string message)
    {
        int end = message.IndexOf('\n');
        return end < 0 ? message : message.Substring(0, end).TrimEnd();
    }
}
