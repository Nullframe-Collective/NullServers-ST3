using Il2Cpp;
using NullServers.Sandbox;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private bool _npcCollect;
    private bool _npcAim = true;
    private int _npcTeam = 1;
    private int _npcPage;
    private int _npcTarget = -1;

    private static int NpcCategory(Volume volume, bool playAs)
    {
        if (volume?.Categories == null)
        {
            return -1;
        }

        for (int index = 0; index < volume.Categories.Count; index++)
        {
            var category = volume.Categories[index];
            if (playAs ? category.isPlayAs && category.teamID == 1 : category.catagoryName == "Spawn AI (Enemy)")
            {
                return index;
            }
        }

        return -1;
    }

    private void NpcCategories(Volume volume)
    {
        for (int index = 0; index < volume.Categories.Count && index < volume.CategoryButtons.Count; index++)
        {
            var category = volume.Categories[index];
            bool spawn = category.catagoryName.StartsWith("Spawn AI (", StringComparison.Ordinal);
            bool collect = category.catagoryName == CollectAi.Category;
            if (!spawn && !collect && !category.isPlayAs)
            {
                continue;
            }

            RectTransform rect = volume.CategoryButtons[index];
            if (!rect)
            {
                continue;
            }

            bool hidden = collect || category.teamID == 0;
            rect.name = hidden ? "NullFrameNpcHidden" : spawn ? "NullFrameSpawnAi" : "NullFramePlayAs";

            foreach (TranslateText translation in rect.GetComponentsInChildren<TranslateText>(true))
            {
                translation.enabled = false;
                Object.DestroyImmediate(translation);
            }

            foreach (Text label in rect.GetComponentsInChildren<Text>(true))
            {
                label.text = spawn ? "Spawn AI" : "Play As…";
            }

            UI_Button native = rect.GetComponent<UI_Button>();
            if (native)
            {
                native.enabled = false;
            }

            Button button = rect.GetComponent<Button>();
            if (button)
            {
                int tab = spawn ? 3 : 4;
                GameUi.OnClick(button, () => Open(volume, tab));
            }

            rect.gameObject.SetActive(!hidden);
        }
    }

    private void NpcPage(bool playAs)
    {
        GameUi.Clear(_body);
        _themeDirty = true;
        var tabs = _ui.Row(_body, 0f, 48f);
        _ui.RowButton(tabs, "NPCs", () =>
        {
            _npcPage = 0;
            NpcPage(playAs);
        }, 0f, 0.49f,
            _npcPage == 0 ? new Color(0.72f, 0.86f, 0.97f) : null);
        _ui.RowButton(tabs, "NPC Settings", () =>
        {
            _npcPage = 1;
            NpcPage(playAs);
        }, 0.51f, 1f,
            _npcPage == 1 ? new Color(0.72f, 0.86f, 0.97f) : null).interactable = _world.IsAdmin;
        if (_npcPage == 1 && _world.IsAdmin)
        {
            NpcSettingsPage();
            return;
        }

        var options = _ui.Row(_body, 60f, 48f);
        _ui.RowButton(options, "Enemy", () =>
        {
            _npcTeam = 1;
            NpcPage(playAs);
        }, 0f, 0.24f,
            _npcTeam == 1 ? new Color(0.72f, 0.86f, 0.97f) : null);
        _ui.RowButton(options, "Ally", () =>
        {
            _npcTeam = 0;
            NpcPage(playAs);
        }, 0.25f, 0.49f,
            _npcTeam == 0 ? new Color(0.72f, 0.86f, 0.97f) : null);
        if (!playAs)
        {
            _ui.RowButton(options, "Survival", () =>
            {
                _npcCollect = false;
                NpcPage(false);
            }, 0.51f, 0.75f,
                !_npcCollect ? new Color(0.72f, 0.86f, 0.97f) : null);
            _ui.RowButton(options, "Collect", () =>
            {
                _npcCollect = true;
                NpcPage(false);
            }, 0.76f, 1f,
                _npcCollect ? new Color(0.72f, 0.86f, 0.97f) : null);
        }

        int categoryIndex = -1;
        for (int index = 0; index < _volume.Categories.Count; index++)
        {
            var category = _volume.Categories[index];
            bool collect = !playAs && _npcCollect;
            if (collect ? category.catagoryName == CollectAi.Category :
                playAs ? category.isPlayAs
                    && category.teamID == _npcTeam : category.catagoryName == (_npcTeam == 1
                        ? "Spawn AI (Enemy)"
                        : "Spawn AI (Ally)"))
            {
                categoryIndex = index;
                break;
            }
        }

        if (categoryIndex < 0)
        {
            return;
        }

        int selectedCategory = categoryIndex;

        if (!playAs && _npcCollect)
        {
            _volume.Categories[selectedCategory].teamID = _npcTeam;
        }

        RectTransform content = _ui.Scroll(_body, "NpcCatalog", 124f).content;
        Canvas.ForceUpdateCanvases();
        float width = Mathf.Max(300f * _ui.Unit, content.rect.width);
        int columns = Mathf.Max(2, Mathf.FloorToInt(width / (145f * _ui.Unit)));
        float cell = width / columns;
        var list = _volume.Categories[selectedCategory].options;

        for (int index = 0; index < list.Count; index++)
        {
            int selected = index;
            var option = list[index];
            Button tile = _ui.Button(content, "", () =>
            {
                _volume.OKFFIBPEDNK(selectedCategory, selected);
                if (playAs)
                {
                    CloseConsole();
                }
            });
            RectTransform rect = tile.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(index % columns * cell, -(index / columns) * (cell + 30f * _ui.Unit));
            rect.sizeDelta = new Vector2(cell - 7f * _ui.Unit, cell - 7f * _ui.Unit);
            var iconRoot = GameUi.Rect("NpcSprite", rect);
            GameUi.Area(iconRoot, 0.06f, 0.06f, 0.94f, 0.94f);
            Image icon = _ui.Image(iconRoot, Color.white, false);
            icon.sprite = option.image;
            icon.preserveAspect = true;
            Text label = _ui.Label(rect, (string)option.optionName, 17, TextAnchor.MiddleCenter);
            GameUi.Area(label.rectTransform, 0f, 0f, 1f, 0f);
            label.rectTransform.offsetMin = new Vector2(0f, -30f * _ui.Unit);
            label.rectTransform.offsetMax = Vector2.zero;
        }

        _ui.Height(content, Mathf.Ceil(list.Count / (float)columns) * (cell / _ui.Unit + 30f));
    }

    private void NpcSettingsPage()
    {
        RectTransform left = GameUi.Rect("NpcTargets", _body);
        GameUi.Area(left, 0f, 0f, 0.28f, 1f);
        left.offsetMax = new Vector2(0f, -62f * _ui.Unit);
        RectTransform targets = _ui.Scroll(left, "Targets").content;
        _ui.RowButton(_ui.Row(targets, 0f), "Aimed NPC", () =>
        {
            _allNpcs = false;
            _npcAim = true;
            _npcTarget = Sandbox.NpcSettings.Aimed();
            NpcPage(_tab == 4);
        });
        _ui.RowButton(_ui.Row(targets, 58f), "All NPCs", () =>
        {
            _allNpcs = true;
            _npcTarget = -1;
            NpcPage(_tab == 4);
        });
        int own = Sandbox.NpcSettings.OwnMonster();

        if (own >= 0)
        {
            _ui.RowButton(_ui.Row(targets, 116f), "My monster", () =>
            {
                _allNpcs = false;
                _npcAim = false;
                _npcTarget = own;
                NpcPage(_tab == 4);
            });
        }

        float y = own >= 0 ? 174f : 120f;

        foreach (var target in Sandbox.NpcSettings.Targets())
        {
            int id = target.Id;
            _ui.RowButton(_ui.Row(targets, y), target.Name + " #" + id, () =>
            {
                _allNpcs = false;
                _npcAim = false;
                _npcTarget = id;
                NpcPage(_tab == 4);
            });
            y += 54f;
        }

        _ui.Height(targets, y);
        RectTransform right = GameUi.Rect("NpcSettings", _body);
        GameUi.Area(right, 0.3f, 0f, 1f, 1f);
        right.offsetMax = new Vector2(0f, -62f * _ui.Unit);
        var content = _ui.Scroll(right, "Settings").content;
        NpcSettings(content, 0f);
    }
}
