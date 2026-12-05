using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Voice;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class LobbySettings
{
    private const string Key = "NullFrame.LegacyLobby";
    private const int FooterFontSize = 30;
    private RectTransform _video;
    private RectTransform _back;
    private Dropdown _legacy;
    private GameObject _voice;
    private readonly List<GameObject> _footer = new();
    private bool _voiceShown;

    internal static bool Legacy => PlayerPrefs.GetInt(Key, 0) == 1;

    internal void Bind(Scene scene, MenuBackground background, MenuMusic music)
    {
        if (!scene.IsValid() || _video && _video.gameObject.scene == scene)
        {
            return;
        }

        OptionsManager options = Object.FindObjectsOfType<OptionsManager>(true).FirstOrDefault(value =>
            value.gameObject.scene == scene && value.name == "OptionsMenu");
        RectTransform video = options ? options.transform.Find("VideoPanel")?.TryCast<RectTransform>() : null;
        if (!video)
        {
            return;
        }

        RectTransform layout = video.Find("Layout")?.TryCast<RectTransform>();
        RectTransform back = video.Find("BackButton")?.TryCast<RectTransform>();
        Transform rowTemplate = layout ? layout.Find("Theatre Mode") : null;
        Button template = back ? back.GetComponent<Button>() : null;
        if (!layout || !template || !rowTemplate || !Child<Dropdown>(rowTemplate))
        {
            return;
        }

        _video = video;
        _back = back;
        _footer.Clear();
        const float extraHeight = 34f;
        video.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, video.rect.height + extraHeight);
        video.anchoredPosition -= new Vector2(0f, extraHeight * video.localScale.y * (0.5f - video.pivot.y));
        Transform sfx = layout.Find("SFXVolume");
        _legacy = AddChoiceRow(layout, rowTemplate, sfx, "NullFrameLegacyLobby", "Legacy Lobby", Legacy, value =>
        {
            PlayerPrefs.SetInt(Key, value ? 1 : 0);
            PlayerPrefs.Save();
        });

        GameUi ui = new(template, 1f / video.localScale.y);
        RectTransform optionsPanel = options.transform.Cast<RectTransform>();
        Camera camera = Camera.main;
        GameObject sound = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Sound");
        background.Bind(optionsPanel, ui, camera);
        music.Bind(optionsPanel, ui, sound ? sound.GetComponent<AudioSource>() : null);

        _voice = FooterButton("VOICE", () => VoiceApi.Settings?.Invoke());
        _voice.name = "NullFrameVoiceSettingsEntry";
        FooterButton("BACKGROUND", background.Open).name = "NullFrameMenuBackgroundEntry";
        FooterButton("MUSIC", music.Open).name = "NullFrameMenuMusicEntry";
        UnifyFont(back);
        UnifyFont(video.Find("ApplyButton"));
        _voiceShown = !VoiceApi.Installed;
        Update();
    }

    internal void Update()
    {
        Sync(_legacy, Legacy);

        if (_voice && _voiceShown != VoiceApi.Installed)
        {
            _voiceShown = VoiceApi.Installed;
            _voice.SetActive(_voiceShown);
            ArrangeFooter();
        }
    }

    private static void Sync(Dropdown dropdown, bool enabled)
    {
        if (dropdown && dropdown.value != (enabled ? 1 : 0))
        {
            dropdown.SetValueWithoutNotify(enabled ? 1 : 0);
            dropdown.RefreshShownValue();
        }
    }

    private static Dropdown AddChoiceRow(RectTransform layout, Transform template, Transform after, string name, string title,
        bool enabled, Action<bool> changed)
    {
        GameObject row = Object.Instantiate(template.gameObject, layout, false).Cast<GameObject>();
        row.name = name;
        row.transform.SetSiblingIndex(after ? after.GetSiblingIndex() + 1 : layout.childCount - 1);
        StripTranslations(row);

        Text label = row.GetComponentsInChildren<Text>(true).FirstOrDefault(text => text.transform.parent == row.transform);
        if (label)
        {
            label.text = title;
        }

        Dropdown dropdown = Child<Dropdown>(row.transform);
        dropdown.onValueChanged = new Dropdown.DropdownEvent();
        dropdown.ClearOptions();
        dropdown.options.Add(new Dropdown.OptionData("Disabled"));
        dropdown.options.Add(new Dropdown.OptionData("Enabled"));
        dropdown.SetValueWithoutNotify(enabled ? 1 : 0);
        dropdown.RefreshShownValue();
        dropdown.onValueChanged.AddListener(DelegateSupport.ConvertDelegate<UnityAction<int>>((Action<int>)(value =>
            changed(value == 1))));
        return dropdown;
    }

    private GameObject FooterButton(string title, Action click)
    {
        GameObject clone = Object.Instantiate(_back.gameObject, _video, false).Cast<GameObject>();
        StripTranslations(clone);
        Button outer = clone.GetComponent<Button>();
        if (outer)
        {
            outer.onClick = new Button.ButtonClickedEvent();
        }

        Text label = Child<Text>(clone.transform);
        Button inner = label ? label.GetComponent<Button>() : null;
        if (label)
        {
            label.text = title;
        }

        Button target = inner ? inner : outer;
        if (target)
        {
            target.onClick = new Button.ButtonClickedEvent();
            target.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(click));
        }

        UnifyFont(clone.transform);
        _footer.Add(clone);
        return clone;
    }

    private void ArrangeFooter()
    {
        if (!_video || !_back)
        {
            return;
        }

        GameObject[] shown = _footer.Where(button => button && button.activeSelf).ToArray();
        float left = _back.anchoredPosition.x;
        float right = _video.rect.width - left;
        float step = (right - left) / (shown.Length + 1);
        for (int index = 0; index < shown.Length; index++)
        {
            RectTransform rect = shown[index].GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = _back.anchorMin;
            rect.anchoredPosition = new Vector2(left + step * (index + 1), _back.anchoredPosition.y);
            Text label = Child<Text>(shown[index].transform);
            if (label)
            {
                label.rectTransform.sizeDelta = new Vector2(step - 6f, label.rectTransform.sizeDelta.y);
            }
        }
    }

    private static void UnifyFont(Transform button)
    {
        Text label = button ? Child<Text>(button) : null;
        if (label && label.resizeTextForBestFit)
        {
            label.resizeTextMaxSize = FooterFontSize;
        }
    }

    private static T Child<T>(Transform root) where T : Component =>
        root.GetComponentInChildren(Il2CppType.Of<T>(), true)?.TryCast<T>();

    private static void StripTranslations(GameObject root)
    {
        foreach (Component translation in root.GetComponentsInChildren(Il2CppType.Of<TranslateText>(), true))
        {
            Object.DestroyImmediate(translation);
        }
    }
}
