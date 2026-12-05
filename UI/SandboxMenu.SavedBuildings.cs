using System.Diagnostics;
using System.Xml;
using Il2CppInterop.Runtime;
using NullServers.Network;
using NullServers.Sandbox;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed partial class SandboxMenu
{
    private const int BuildingsPerPage = 8;
    private readonly Queue<(RawImage Image, SavedBuilding Building)> _buildingPreviews = new();
    private readonly List<Texture2D> _buildingPictures = new();
    private string _buildingName = "";
    private string _selectedBuilding;
    private int _savedBuildingPage;

    private void SavedBuildings()
    {
        RectTransform actions = _ui.Row(_body, 58f, 48f);
        _ui.Field(actions, 0f, 0.46f, _buildingName, "Building name...", value => _buildingName = value, 64);
        _ui.RowButton(actions, "Save my props", () => SavedAction(() =>
        {
            _world.Building.SaveBuilding(_buildingName);
            _selectedBuilding = _buildingName.Trim() + ".xml";
            _savedBuildingPage = 0;
            _world.SetStatus("Saved " + _selectedBuilding);
            Building();
        }), 0.47f, 0.72f);
        _ui.RowButton(actions, "Open folder", () => SavedAction(() =>
        {
            Directory.CreateDirectory(SandboxBuilding.SaveDirectory);
            using var folder = Process.Start(new ProcessStartInfo(SandboxBuilding.SaveDirectory) { UseShellExecute = true });
        }), 0.73f);

        RectTransform command = _ui.Row(_body, 112f, 43f);
        Text selection = _ui.Label(command, "Choose a saved building.", 19);
        GameUi.Area(selection.rectTransform, 0f, 0f, 0.52f, 1f);

        string[] files = [];
        SavedAction(() =>
        {
            Directory.CreateDirectory(SandboxBuilding.SaveDirectory);
            files = Directory.GetFiles(SandboxBuilding.SaveDirectory, "*.xml")
                .OrderByDescending(File.GetLastWriteTimeUtc).ThenBy(
                    path => Path.GetFileName(path),
                    StringComparer.OrdinalIgnoreCase).ToArray();
        });

        int pageCount = Mathf.Max(1, Mathf.CeilToInt(files.Length / (float)BuildingsPerPage));
        _savedBuildingPage = Mathf.Clamp(_savedBuildingPage, 0, pageCount - 1);
        SavedBuilding selected = null;
        var spawn = _ui.RowButton(command, "Spawn building", () => SavedAction(() =>
        {
            if (selected == null)
            {
                return;
            }

            string error = _world.Building.RestoreBuilding(selected);
            _world.SetStatus(error ?? $"Spawned {selected.Props.Length} props.");
        }), 0.52f, 0.8f);
        spawn.interactable = false;
        _ui.RowButton(command, "Refresh", Building, 0.81f);

        RectTransform content = _ui.Scroll(_body, "SavedBuildingCatalog", 164f, 48f).content;
        Canvas.ForceUpdateCanvases();
        float width = Mathf.Max(300f * _ui.Unit, content.rect.width);
        int columns = Mathf.Clamp(Mathf.FloorToInt(width / (150f * _ui.Unit)), 2, 4);
        float cell = width / columns;
        string[] page = files.Skip(_savedBuildingPage * BuildingsPerPage).Take(BuildingsPerPage).ToArray();

        for (int index = 0; index < page.Length; index++)
        {
            string file = Path.GetFileName(page[index]);
            SavedBuilding building = null;
            string error = SavedError(() =>
            {
                using FileStream stream = File.OpenRead(page[index]);
                building = SavedBuilding.Read(stream);
            });

            void Select()
            {
                _selectedBuilding = file;
                selected = building;
                bool sameMap = building != null
                    && string.Equals(building.Map, SandboxBuilding.CurrentMap, StringComparison.Ordinal);
                spawn.interactable = sameMap && _world.Building.CanRestore;
                selection.text = Path.GetFileNameWithoutExtension(file);
                if (error != null)
                {
                    _world.SetStatus("Cannot read " + file + ". " + error);
                }
                else if (!sameMap)
                {
                    _world.SetStatus("Open " + building.Map + " to spawn this building.");
                }
                else if (!_world.Building.CanRestore)
                {
                    _world.SetStatus("Only the host can spawn saved buildings.");
                }
            }

            Button tile = _ui.Button(content, "", Select);
            RectTransform rect = tile.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(index % columns * cell, -(index / columns) * cell);
            rect.sizeDelta = new Vector2(cell - 7f * _ui.Unit, cell - 7f * _ui.Unit);

            if (building != null)
            {
                RectTransform icon = GameUi.Rect("BuildingThumbnail", rect);
                GameUi.Area(icon, 0.15f, 0.30f, 0.85f, 0.98f);
                RawImage image = GameUi.Add<RawImage>(icon.gameObject);
                image.raycastTarget = false;
                image.enabled = false;
                _buildingPreviews.Enqueue((image, building));
            }

            Text caption = _ui.Label(rect, Path.GetFileNameWithoutExtension(file), 18, TextAnchor.MiddleCenter);
            GameUi.Area(caption.rectTransform, 0.03f, 0.15f, 0.97f, 0.30f);
            Text details = _ui.Label(rect, building == null
                ? "Invalid XML"
                : $"{building.Map} · {building.Props.Length} props", 15,
                TextAnchor.MiddleCenter);
            GameUi.Area(details.rectTransform, 0.03f, 0.01f, 0.97f, 0.15f);

            if (file == _selectedBuilding)
            {
                Select();
            }
        }

        _ui.Height(content, Mathf.Ceil(page.Length / (float)columns) * cell / _ui.Unit);
        if (page.Length == 0)
        {
            _ui.Label(
                _ui.Row(content, 0f, 62f),
                "No saved buildings yet. Save your props or copy an XML file into the folder.",
                20);
        }

        RectTransform footer = GameUi.Rect("SavedBuildingPages", _body);
        GameUi.Area(footer, 0f, 0f, 1f, 0f);
        _ui.Height(footer, 42f);
        footer.pivot = new Vector2(0.5f, 0f);
        footer.anchoredPosition = Vector2.zero;
        _ui.RowButton(footer, "Previous", () =>
        {
            _savedBuildingPage--;
            Building();
        }, 0f, 0.24f).interactable = _savedBuildingPage > 0;
        Text counter = _ui.Label(footer, $"Page {_savedBuildingPage + 1} / {pageCount}", 18, TextAnchor.MiddleCenter);
        GameUi.Area(counter.rectTransform, 0.25f, 0f, 0.75f, 1f);
        _ui.RowButton(footer, "Next", () =>
        {
            _savedBuildingPage++;
            Building();
        }, 0.76f).interactable = _savedBuildingPage + 1 < pageCount;
    }

    private void UpdateSavedPreviews()
    {
        if (!_buildingPreviews.TryDequeue(out var entry) || !entry.Image)
        {
            return;
        }

        SavedAction(() =>
        {
            Texture2D picture = _world.Assets.BuildingPreview(entry.Building);
            if (!picture)
            {
                return;
            }

            _buildingPictures.Add(picture);
            entry.Image.texture = picture;
            entry.Image.enabled = true;
        });
    }

    private void ClearSavedPreviews()
    {
        _buildingPreviews.Clear();
        foreach (Texture2D picture in _buildingPictures)
        {
            Object.Destroy(picture);
        }

        _buildingPictures.Clear();
    }

    private void SavedAction(Action action)
    {
        string error = SavedError(action);
        if (error != null)
        {
            _world.SetStatus(error);
        }
    }

    private static string SavedError(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or XmlException or
            FormatException or OverflowException or ArgumentException or InvalidOperationException or Il2CppException or
            System.ComponentModel.Win32Exception)
        {
            return error.Message;
        }
    }
}
