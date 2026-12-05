using Il2CppInterop.Runtime;
using NullServers.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NullServers.Voice;

internal sealed class VoiceSettingsEntry
{
    private Button _button;
    private float _nextScan;

    internal void Update()
    {
        if (SceneManager.GetActiveScene().name == "MainMenu")
        {
            return;
        }

        if (_button)
        {
            _button.gameObject.SetActive(VoiceApi.Installed);
        }

        if (!VoiceApi.Installed || Time.unscaledTime < _nextScan)
        {
            return;
        }

        _nextScan = Time.unscaledTime + 1f;
        foreach (Slider slider in UnityEngine.Object.FindObjectsOfType<Slider>())
        {
            Transform panel = slider.transform.parent;
            while (panel && !panel.name.Contains("Option", StringComparison.OrdinalIgnoreCase) &&
                !panel.name.Contains("Settings", StringComparison.OrdinalIgnoreCase))
            {
                panel = panel.parent;
            }

            if (!panel || panel.name.StartsWith("NullFrame"))
            {
                continue;
            }

            if (_button && _button.transform.parent == panel)
            {
                return;
            }

            Button template = panel.GetComponentsInChildren<Button>(true).FirstOrDefault();
            if (!template)
            {
                continue;
            }

            if (_button)
            {
                UnityEngine.Object.Destroy(_button.gameObject);
            }

            GameUi ui = new(template);
            _button = ui.Button(panel, "Voice Chat", () => VoiceApi.Settings?.Invoke());
            _button.name = "NullFrameVoiceSettingsEntry";
            RectTransform rect = _button.GetComponent<RectTransform>();
            GameUi.Area(rect, 0.42f, 0.20f, 0.62f, 0.26f);
            return;
        }
    }
}
