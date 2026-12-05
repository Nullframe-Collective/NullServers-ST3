using System.Text.Json;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;
using NullServers.Content;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed partial class SandboxAssets
{
    private readonly List<GameObject> _packPrefabs = new();
    private readonly Dictionary<string, PropPackSource> _localProps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PropPackSource> _offeredProps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FrameworkAsset> _downloadedProps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _propChecks = new(StringComparer.Ordinal);
    private readonly HashSet<string> _packRuntimeIds = new(StringComparer.Ordinal);

    internal string PackError { get; private set; }

    internal void LoadPropPacks()
    {
        string directory = ContentFolders.PathFor(MelonEnvironment.UserDataDirectory, "Props");
        Directory.CreateDirectory(directory);
        PackError = null;
        _localProps.Clear();

        foreach (string folder in PropFolders(directory).Take(PropPack.MaxPacks))
        {
            try
            {
                PropPackSource source = PropPack.Read(folder, root: directory);
                MountProp(source);
                _localProps.TryAdd(source.Asset.Id, source);
            }
            catch (Exception exception)
            {
                PackError = Path.GetFileName(folder) + ": " + exception.Message;
                MelonLogger.Warning("Custom props: " + PackError);
            }
        }
    }

    internal static IEnumerable<string> PropFolders(string directory)
    {
        foreach (string folder in Directory.GetDirectories(directory).OrderBy(path => path, StringComparer.Ordinal))
        {
            if (File.Exists(Path.Combine(folder, "prop.json")))
            {
                yield return folder;
                continue;
            }

            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            foreach (string inner in Directory.GetDirectories(folder).OrderBy(path => path, StringComparer.Ordinal))
            {
                if (File.Exists(Path.Combine(inner, "prop.json")))
                {
                    yield return inner;
                }
            }
        }
    }

    internal FrameworkAsset[] PropsForHost()
    {
        _offeredProps.Clear();
        foreach (PropPackSource source in _localProps.Values)
        {
            try
            {
                if (!source.Shareable)
                {
                    throw new InvalidDataException("The prop pack uses a file or directory link.");
                }

                if (!_propChecks.TryGetValue(source.Asset.Hash, out string error))
                {
                    _propChecks[source.Asset.Hash] = error = PackFiles.InspectProp(source.Bundle);
                }

                if (error != null)
                {
                    throw new InvalidDataException(error);
                }

                _offeredProps.Add(source.Asset.Id, source);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or InvalidDataException)
            {
                MelonLogger.Warning("Cannot share prop " + source.Asset.DisplayName + ": " + exception.Message);
            }
        }

        return _offeredProps.Values.Select(source => source.Asset)
            .OrderBy(asset => asset.Id, StringComparer.Ordinal)
            .ToArray();
    }

    internal FrameworkAsset[] InstalledProps(FrameworkManifest required) => required.PropAssets.Where(asset =>
        _localProps.ContainsKey(asset.Id) || _downloadedProps.ContainsKey(asset.Id)).ToArray();

    internal PropPackSource FindPropPack(string id) => _offeredProps.GetValueOrDefault(id);

    internal bool CanShareProp(string runtimeId, FrameworkManifest manifest) =>
        !_packRuntimeIds.Contains(runtimeId) ||
        manifest.PropAssets.Any(asset => FindPropPack(asset.Id)?.RuntimeId == runtimeId);

    internal void MountDownloadedProp(string directory, FrameworkAsset expected)
    {
        PropPackSource source = PropPack.Read(directory, downloaded: true,
            root: ContentFolders.PathFor(MelonEnvironment.UserDataDirectory, "Props"));
        if (source.Asset.Id != expected.Id || source.Asset.Hash != expected.Hash || !source.Shareable)
        {
            throw new InvalidDataException("The verified prop pack changed before it could be loaded.");
        }

        MountProp(source);
        _downloadedProps[source.Asset.Id] = source.Asset;
    }

    private void MountProp(PropPackSource pack)
    {
        if (_entries.ContainsKey(pack.RuntimeId))
        {
            return;
        }

        Il2CppAssetBundle bundle = Il2CppAssetBundleManager.LoadFromFile(pack.Bundle);
        if (bundle == null)
        {
            throw new InvalidDataException("Cannot load prop bundle.");
        }

        GameObject source;
        try
        {
            source = bundle.Load<GameObject>(pack.Pack.Prefab);
        }
        finally
        {
            bundle.Unload(false);
        }

        if (!SafeProp(source))
        {
            throw new InvalidDataException("Prop needs bounded mesh geometry and must not contain actors or game managers.");
        }

        source.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        _packPrefabs.Add(source);
        _packRuntimeIds.Add(pack.RuntimeId);
        Add(new Entry(pack.RuntimeId, pack.Pack.Name, null, source));
        Revision++;
    }
}
