using NullServers.Customization;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class ChatMessageView : IDisposable
{
    private sealed record Preview(RectTransform Frame, RawImage Image, AspectRatioFitter Fit, Text Status);

    private readonly RectTransform _root;
    private readonly Text _text;
    private readonly LayoutElement _layout;
    private readonly List<Preview> _previews = new();

    internal bool Alive => _root && _text;

    internal ChatMessageView(Transform root)
    {
        _root = root ? root.TryCast<RectTransform>() : null;
        _text = root ? root.Find("Text")?.GetComponent<Text>() : null;
        if (!Alive)
        {
            return;
        }

        Transform name = root.Find("Name");
        if (name)
        {
            name.gameObject.SetActive(false);
        }

        foreach (LayoutGroup group in _root.GetComponents<LayoutGroup>())
        {
            group.enabled = false;
        }

        ContentSizeFitter fitter = _root.GetComponent<ContentSizeFitter>();
        if (fitter)
        {
            fitter.enabled = false;
        }

        _layout = _root.GetComponent<LayoutElement>() ?? GameUi.Add<LayoutElement>(_root.gameObject);
        _text.supportRichText = true;
        _text.color = Color.white;
        _text.resizeTextForBestFit = false;
        _text.horizontalOverflow = HorizontalWrapMode.Wrap;
        _text.verticalOverflow = VerticalWrapMode.Overflow;
        _text.raycastTarget = false;
        _text.alignment = TextAnchor.UpperLeft;
    }

    internal void Update(string line, string[] images, SkinTextures textures)
    {
        if (!Alive)
        {
            return;
        }

        _text.supportRichText = true;
        _text.color = Color.white;
        if (_text.text != line)
        {
            _text.text = line;
        }

        float width = _root.rect.width;
        if (width <= 1f)
        {
            width = _root.parent?.TryCast<RectTransform>()?.rect.width ?? 480f;
        }

        width = Mathf.Max(80f, width - 12f);
        Place(_text.rectTransform, 0f, width, 1f);
        float y = Mathf.Max(_text.fontSize * 1.3f, _text.preferredHeight) + 6f;
        Place(_text.rectTransform, 0f, width, y);
        int count = images?.Length ?? 0;

        while (_previews.Count < count)
        {
            RectTransform frame = GameUi.Rect("ChatImage", _root);
            RawImage image = GameUi.Add<RawImage>(GameUi.Rect("Preview", frame).gameObject);
            image.raycastTarget = false;
            AspectRatioFitter fit = GameUi.Add<AspectRatioFitter>(image.gameObject);
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            Text status = GameUi.Add<Text>(GameUi.Rect("Status", frame).gameObject);
            status.font = _text.font;
            status.fontSize = Mathf.Max(12, _text.fontSize - 2);
            status.color = _text.color;
            status.alignment = TextAnchor.MiddleCenter;
            status.supportRichText = false;
            status.raycastTarget = false;
            _previews.Add(new Preview(frame, image, fit, status));
        }

        for (int i = 0; i < _previews.Count; i++)
        {
            Preview preview = _previews[i];
            preview.Frame.gameObject.SetActive(i < count);
            if (i >= count)
            {
                continue;
            }

            float height = Mathf.Clamp(_text.fontSize * 5f, 80f, 180f);
            Place(preview.Frame, y, Mathf.Min(width, 360f), height);
            y += height + 6f;
            if (!_root.gameObject.activeInHierarchy)
            {
                continue;
            }

            Texture2D texture = textures.Get(images[i]);
            preview.Image.texture = texture;
            preview.Image.enabled = texture;
            preview.Status.gameObject.SetActive(!texture);
            if (texture)
            {
                preview.Fit.aspectRatio = (float)texture.width / texture.height;
            }
            else
            {
                preview.Status.text = textures.ErrorFor(new[] { images[i] }) == null
                    ? "Loading image..."
                    : "Image unavailable";
            }
        }

        if (!Mathf.Approximately(_layout.preferredHeight, y))
        {
            _layout.preferredHeight = y;
            _root.sizeDelta = new Vector2(_root.sizeDelta.x, y);
            LayoutRebuilder.MarkLayoutForRebuild(_root);
        }
    }

    private static void Place(RectTransform rect, float top, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(6f, -top);
        rect.sizeDelta = new Vector2(width, height);
    }

    public void Dispose()
    {
        foreach (Preview preview in _previews)
        {
            if (preview.Frame)
            {
                Object.Destroy(preview.Frame.gameObject);
            }
        }

        _previews.Clear();
    }
}
