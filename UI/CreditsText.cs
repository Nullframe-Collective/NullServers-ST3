using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Additional;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class CreditsText
{
    private const float RetryDelay = 60f;

    private Task<string> _download;
    private string _text;
    private float _nextDownload;
    private CreditsLoader _loader;
    private float _nextSearch;

    public void Update()
    {
        if (SceneManager.GetActiveScene().name != "MainMenu")
        {
            _loader = null;
            return;
        }

        if (_text == null && !Downloaded())
        {
            return;
        }

        if (_loader == null)
        {
            if (Time.unscaledTime < _nextSearch)
            {
                return;
            }

            _nextSearch = Time.unscaledTime + 1f;
            _loader = Object.FindObjectsOfType(Il2CppType.Of<CreditsLoader>(), true)
                .Select(found => found.TryCast<CreditsLoader>())
                .FirstOrDefault(found => found != null);
            if (_loader == null)
            {
                return;
            }
        }

        if (!_loader.isActiveAndEnabled)
        {
            return;
        }

        Text label = _loader.Label;
        if (label && label.text != _text)
        {
            _loader.StopAllCoroutines();
            label.text = _text;
        }
    }

    private bool Downloaded()
    {
        if (_download == null)
        {
            if (Time.unscaledTime < _nextDownload)
            {
                return false;
            }

            _download = CommunityText.Download(CommunityText.CreditsUrl, CancellationToken.None);
            return false;
        }

        if (!_download.IsCompleted)
        {
            return false;
        }

        Task<string> finished = _download;
        _download = null;
        if (finished.IsCompletedSuccessfully && !string.IsNullOrWhiteSpace(finished.Result))
        {
            _text = finished.Result;
            return true;
        }

        if (finished.Exception != null)
        {
            MelonLoader.MelonLogger.Warning("Could not load the credits: " + finished.Exception.GetBaseException().Message);
        }

        _nextDownload = Time.unscaledTime + RetryDelay;
        return false;
    }
}
