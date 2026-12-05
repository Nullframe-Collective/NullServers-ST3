using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class MenuMediaDialog : IDisposable
{
    private readonly RectTransform _root;
    private readonly Text _status;

    internal MenuMediaDialog(
        RectTransform options,
        GameUi ui,
        string title,
        string prompt,
        string chooseLabel,
        Action choose,
        Action reset)
    {
        _root = GameUi.Rect(title.Replace(" ", "") + "Dialog", options);
        ui.Image(_root, new Color(0f, 0f, 0f, 0.64f));
        RectTransform panel = GameUi.Rect("MediaPanel", _root);
        GameUi.Area(panel, 0.28f, 0.34f, 0.72f, 0.66f);
        ui.Image(panel, new Color(0.04f, 0.04f, 0.05f, 0.98f));
        Text heading = ui.Label(panel, title, 38, TextAnchor.MiddleCenter);
        GameUi.Area(heading.rectTransform, 0.05f, 0.74f, 0.95f, 0.95f);
        _status = ui.Label(panel, prompt, 23, TextAnchor.MiddleCenter);
        GameUi.Area(_status.rectTransform, 0.08f, 0.55f, 0.92f, 0.75f);
        GameUi.Fit(_status, 16, 25);

        Button select = ui.Button(panel, chooseLabel, choose);
        Button restore = ui.Button(panel, "Restore Default", reset);
        Button done = ui.Button(panel, "Done", Close);
        GameUi.Area(select.GetComponent<RectTransform>(), 0.08f, 0.31f, 0.49f, 0.52f);
        GameUi.Area(restore.GetComponent<RectTransform>(), 0.51f, 0.31f, 0.92f, 0.52f);
        GameUi.Area(done.GetComponent<RectTransform>(), 0.31f, 0.07f, 0.69f, 0.24f);
        Close();
    }

    internal void Open()
    {
        _root.SetAsLastSibling();
        _root.gameObject.SetActive(true);
    }

    private void Close() => _root.gameObject.SetActive(false);

    internal void Status(string message) => _status.text = message;

    internal void Update()
    {
        if (_root && _root.gameObject.activeSelf && !_root.gameObject.activeInHierarchy)
        {
            Close();
        }
    }

    public void Dispose()
    {
        if (_root)
        {
            Object.Destroy(_root.gameObject);
        }
    }
}
