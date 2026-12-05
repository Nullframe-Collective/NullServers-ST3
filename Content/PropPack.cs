using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NullServers.Network;

namespace NullServers.Content;

internal sealed record PropPack(string Id, string Name, string Prefab, string Bundle = "bundle")
{
    internal const int MaxPacks = 128;
    internal const long BundleLimit = 64L * 1024 * 1024;
    internal const int DefinitionLimit = 4096;

    internal bool Valid =>
        Id is { Length: > 0 and <= 64 } &&
        Id.All(character => character is >= 'a' and <= 'z'
            or >= 'A' and <= 'Z'
            or >= '0' and <= '9'
            or ':'
            or '_'
            or '-'
            or '.') &&
        Name is { Length: > 0 and <= 80 } &&
        Prefab is { Length: > 0 and <= 128 } && !Prefab.Any(char.IsControl) &&
        Bundle is { Length: > 0 and <= 100 } && Bundle == Path.GetFileName(Bundle) &&
        Bundle is not "." and not ".." && !Bundle.Any(character => char.IsControl(character)
            || "<>:\"/\\|?*".Contains(character));

    internal static string TransferId(string hash) => "prop:" + hash.ToLowerInvariant();

    internal static PropPackSource Read(string directory, bool downloaded = false, string root = null)
    {
        string definition = Path.Combine(directory, "prop.json");
        FileInfo jsonFile = new(definition);
        if (!jsonFile.Exists || jsonFile.Length > DefinitionLimit)
        {
            throw new InvalidDataException("Missing or oversized prop.json.");
        }

        string json = File.ReadAllText(definition);
        PropPack pack = JsonSerializer.Deserialize<PropPack>(json);
        if (pack?.Valid != true)
        {
            throw new InvalidDataException("Invalid prop.json.");
        }

        string bundle = Path.Combine(directory, downloaded ? "bundle" : pack.Bundle);
        if (!downloaded && !File.Exists(bundle) && File.Exists(Path.Combine(directory, "bundle")))
        {
            bundle = Path.Combine(directory, "bundle");
        }

        FileInfo bundleFile = new(bundle);
        if (!bundleFile.Exists || bundleFile.Length is <= 0 or > BundleLimit)
        {
            throw new InvalidDataException("Missing prop bundle or file exceeds 64 MB.");
        }

        string bundleHash = PackFiles.Sha256(bundle);
        string identity = PackFiles.ContentHash(bundleHash, json);
        string runtime = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(bundleHash + "\n" + pack.Prefab)));
        string runtimeId = "prop:" + pack.Id + ":" + runtime;
        (string group, string folder) = root == null ? (null, null) : Location(directory, root);
        FrameworkAsset asset = new(TransferId(identity), identity, pack.Name.Any(char.IsControl) ? pack.Id : pack.Name, folder)
        {
            Group = group
        };
        return new PropPackSource(pack, asset, runtimeId, jsonFile, bundleFile);
    }

    internal static (string Group, string Folder) Location(string directory, string root)
    {
        string full = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string folder = Path.GetFileName(full);
        string parent = Path.GetDirectoryName(full);
        root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!PackFiles.SafeFolder(folder) || parent == null)
        {
            return (null, null);
        }

        if (string.Equals(parent, root, StringComparison.OrdinalIgnoreCase))
        {
            return (null, folder);
        }

        string group = Path.GetFileName(parent);
        return string.Equals(Path.GetDirectoryName(parent), root, StringComparison.OrdinalIgnoreCase) && PackFiles.SafeFolder(group)
            ? (group, folder)
            : (null, null);
    }
}

internal sealed record PropPackSource(
    PropPack Pack,
    FrameworkAsset Asset,
    string RuntimeId,
    FileInfo Descriptor,
    FileInfo Source)
{
    internal string Definition => Descriptor.FullName;
    internal string Bundle => Source.FullName;

    internal string File(string name) => name switch
    {
        "bundle" => Bundle,
        "prop.json" => Definition,
        _ => null
    };

    internal bool Shareable
    {
        get
        {
            try
            {
                return (System.IO.File.GetAttributes(Path.GetDirectoryName(Definition)) & FileAttributes.ReparsePoint) == 0 &&
                    Matches(Descriptor) && Matches(Source);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    private static bool Matches(FileInfo original)
    {
        FileInfo current = new(original.FullName);
        return current.Exists && (current.Attributes & FileAttributes.ReparsePoint) == 0 &&
            current.Length == original.Length && current.LastWriteTimeUtc == original.LastWriteTimeUtc;
    }
}
