using NullServers.Sandbox;

namespace NullServers.Game;

public static class MovementAllowance
{
    public const float Ceiling = 40f;
    private const float Slack = 0.25f;
    private static readonly Dictionary<string, float> Limits = new();

    public static float Limit
    {
        get
        {
            float limit = SandboxWorld.AdminSpeedLimit();
            foreach (float value in Limits.Values)
            {
                limit = Math.Max(limit, value);
            }

            return limit;
        }
    }

    public static void Set(string owner, float speed)
    {
        if (string.IsNullOrEmpty(owner))
        {
            return;
        }

        if (speed <= 0f || float.IsNaN(speed))
        {
            Limits.Remove(owner);
            return;
        }

        Limits[owner] = Math.Min(speed, Ceiling);
    }

    public static void Clear(string owner)
    {
        if (!string.IsNullOrEmpty(owner))
        {
            Limits.Remove(owner);
        }
    }

    internal static void Reset() => Limits.Clear();

    internal static bool Covers(float speed)
    {
        if (float.IsNaN(speed) || float.IsInfinity(speed))
        {
            return false;
        }

        float limit = Limit;
        return limit > 0f && speed <= limit + Slack;
    }
}
