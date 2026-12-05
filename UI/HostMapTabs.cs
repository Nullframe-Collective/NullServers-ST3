using System.Reflection;
using Il2Cpp;
using MelonLoader;
using NullServers.Additional;
using UnityEngine;
using NativeMaps = Il2CppSystem.Collections.Generic.List<Il2Cpp.LobbyMenu.AllMaps>;

namespace NullServers.UI;

internal static class HostMapTabs
{
    private const int Custom = 2;
    private const int PageSize = 20;
    private const string S3Caption = "S3 MAPS</size>";
    private const string S2Caption = "S2 MAPS</size>";
    private static readonly string[] Labels = ["S3", "S2", "CUSTOM"];
    private static LobbyMenu _drawing;
    private static LobbyMenu _catalogMenu;
    private static bool _allowCustom;
    private static bool _enabled;
    private static float _refreshAt;
    private static NativeMaps _stockS2;
    private static NativeMaps _customMaps;
    private static (object Info, LobbyMenu.AllMaps Map)[] _registered = [];
    private static int _page;
    private static readonly HashSet<object> PreviewAttempted = new();

    internal static void Begin(LobbyMenu menu)
    {
        if (menu.IsSolo)
        {
            if (menu.MapTab == Custom)
            {
                SelectTab(menu, 0);
            }

            return;
        }

        _drawing = menu;
        _allowCustom = Frameworks.Allows(Dependencies.Maps);
        bool enabled = _allowCustom && Frameworks.Maps?.Enabled == true;
        if (_catalogMenu != menu || _enabled != enabled || Time.unscaledTime >= _refreshAt)
        {
            RefreshCatalog(menu, enabled);
        }

        if (menu.MapTab == Custom && _customMaps == null)
        {
            SelectTab(menu, 0);
        }
        else if (menu.MapTab == Custom)
        {
            SetMaps(menu, _customMaps);
            PreviewSelected(menu);
        }
        else if (menu.MapTab == 1 && _stockS2 != null)
        {
            SetMaps(menu, _stockS2);
        }
    }

    internal static void End() => _drawing = null;

    private static void RefreshCatalog(LobbyMenu menu, bool enabled)
    {
        FrameworkAddon addon = Frameworks.Maps;
        var installed = addon?.Installed.Select(info =>
            (Info: info, Map: addon.Read<LobbyMenu.AllMaps>(
                info.GetType(),
                "Map",
                info))).Where(entry => entry.Map != null).ToArray() ?? [];
        HashSet<IntPtr> customIds = installed.Select(entry => entry.Map.Pointer).ToHashSet();
        LobbyMenu.AllMaps[] s2 = menu.S2MapSource?.ToArray().AsEnumerable().ToArray() ?? [];
        LobbyMenu.AllMaps[] stock = s2.Where(map => map != null && !customIds.Contains(map.Pointer)).ToArray();
        _stockS2 = stock.Length == s2.Length ? null : NativeList(stock);

        var available = enabled ? installed.Where(entry => addon.Read<bool>(
            entry.Info.GetType(),
            "IsAvailable",
            entry.Info))
            .OrderBy(entry => (string)entry.Map.mapName, StringComparer.OrdinalIgnoreCase).ToArray() : [];
        if (_catalogMenu != menu || !_registered.SequenceEqual(available))
        {
            _page = _catalogMenu != menu ? 0 : Math.Min(_page, Math.Max(0, (available.Length - 1) / PageSize));
            _registered = available;
            _customMaps = CustomPage();
        }

        _catalogMenu = menu;
        _enabled = enabled;
        _refreshAt = Time.unscaledTime + 0.5f;
    }

    private static NativeMaps NativeList(IEnumerable<LobbyMenu.AllMaps> entries)
    {
        NativeMaps list = new();
        foreach (LobbyMenu.AllMaps map in entries)
        {
            list.Add(map);
        }

        return list;
    }

    private static NativeMaps CustomPage() => _registered.Length == 0 ? null :
        NativeList(_registered.Skip(_page * PageSize).Take(PageSize).Select(entry => entry.Map));

    private static void SetMaps(LobbyMenu menu, NativeMaps maps)
    {
        NativeMaps current = menu.ActiveMaps;
        if (current?.Pointer == maps.Pointer)
        {
            return;
        }

        int index = menu.MapIndex;
        IntPtr selected = current != null
            && index >= 0
            && index < current.Count ? (current[index]?.Pointer ?? IntPtr.Zero) : IntPtr.Zero;
        menu.ActiveMaps = maps;
        menu.MapIndex = Math.Max(0, Array.FindIndex(maps.ToArray()
            .AsEnumerable()
            .ToArray(), map => map.Pointer == selected));
    }

    private static void SelectTab(LobbyMenu menu, int tab)
    {
        menu.MapTab = tab;
        if (tab == Custom)
        {
            menu.ActiveMaps = _customMaps;
            menu.MapIndex = 0;
        }
        else
        {
            menu.RebuildMapList();
            if (tab == 1 && _stockS2 != null && _catalogMenu == menu)
            {
                SetMaps(menu, _stockS2);
            }
        }
    }

    private static void PreviewSelected(LobbyMenu menu)
    {
        int index = menu.MapIndex;
        if (index < 0 || index >= _customMaps.Count)
        {
            return;
        }

        var (info, map) = _registered[_page * PageSize + index];
        if (map.mapPreview || !PreviewAttempted.Add(info))
        {
            return;
        }

        FrameworkAddon addon = Frameworks.Maps;
        string directory = addon.Text(info, "Path");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        try
        {
            map.mapPreview = addon.Call<Sprite>(
                addon.Core,
                "LoadNewSprite",
                Path.Combine(directory, "preview.png"),
                100f,
                SpriteMeshType.Tight);
        }
        catch (TargetInvocationException exception)
        {
            MelonLogger.Warning("Custom map preview: " + (exception.InnerException?.Message ?? exception.Message));
        }
    }

    internal static bool BeforeButton(Rect rect, ref string caption, GUIStyle style, ref bool result)
    {
        LobbyMenu menu = _drawing;
        if (!menu || caption?.StartsWith("<size=", StringComparison.Ordinal) != true)
        {
            return true;
        }

        if (caption.EndsWith(S2Caption, StringComparison.Ordinal))
        {
            if (_allowCustom)
            {
                result = false;
                return false;
            }

            caption = caption.Replace(S2Caption, "S2</size>");
            return true;
        }

        if (!caption.EndsWith(S3Caption, StringComparison.Ordinal))
        {
            return true;
        }

        if (!_allowCustom)
        {
            caption = caption.Replace(S3Caption, "S3</size>");
            return true;
        }

        string size = caption[..^S3Caption.Length];
        bool enabled = GUI.enabled;
        Color background = GUI.backgroundColor;
        rect.width *= 2f / Labels.Length;
        try
        {
            for (int tab = 0; tab < Labels.Length; tab++)
            {
                GUI.enabled = enabled && (tab != Custom || _customMaps != null);
                GUI.backgroundColor = menu.MapTab == tab ? new Color(0.7f, 0f, 0f, 0.8f) : Color.white;
                if (GUI.Button(rect, size + Labels[tab] + "</size>", style) && menu.MapTab != tab)
                {
                    SelectTab(menu, tab);
                }

                rect.x += rect.width;
            }

            GUI.enabled = enabled;
            GUI.backgroundColor = background;
            if (menu.MapTab == Custom && _registered.Length > PageSize)
            {
                DrawPages(rect, style);
            }
        }
        finally
        {
            GUI.enabled = enabled;
            GUI.backgroundColor = background;
        }

        result = false;
        return false;
    }

    private static void DrawPages(Rect rect, GUIStyle style)
    {
        int count = (_registered.Length + PageSize - 1) / PageSize;
        rect.x -= rect.width * Labels.Length;
        rect.y += rect.height + 3f;
        rect.height *= 0.65f;
        int page = _page;

        if (GUI.Button(rect, "‹", style) && page > 0)
        {
            page--;
        }

        rect.x += rect.width;
        GUI.Label(rect, $"{_page + 1} / {count}", style);
        rect.x += rect.width;
        if (GUI.Button(rect, "›", style) && page + 1 < count)
        {
            page++;
        }

        if (page == _page)
        {
            return;
        }

        _page = page;
        _customMaps = CustomPage();
        SelectTab(_drawing, Custom);
    }
}
