using UnityEngine;

namespace NullServers.Additional;

internal static class FrameRateControl
{
    private static int _maximum = -1;

    internal static void Configure(int maximum)
    {
        _maximum = Math.Max(-1, maximum);
        Apply();
    }

    internal static void Target(ref int value)
    {
        if (_maximum >= 0)
        {
            value = _maximum == 0 ? -1 : _maximum;
        }
    }

    internal static void VSync(ref int value)
    {
        if (_maximum >= 0)
        {
            value = 0;
        }
    }

    internal static void Apply()
    {
        if (_maximum < 0)
        {
            return;
        }

        int target = _maximum == 0 ? -1 : _maximum;
        if (QualitySettings.vSyncCount != 0)
        {
            QualitySettings.vSyncCount = 0;
        }

        if (Application.targetFrameRate != target)
        {
            Application.targetFrameRate = target;
        }
    }
}
