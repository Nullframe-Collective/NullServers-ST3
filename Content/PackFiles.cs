using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NullServers.Additional;

namespace NullServers.Content;

internal static class PackFiles
{
    internal const long BundleLimit = 256L * 1024 * 1024;
    internal const long DefinitionLimit = 256 * 1024;
    internal const long ImageLimit = 4 * 1024 * 1024;
    internal const long DownloadLimit = 1024L * 1024 * 1024;

    private static readonly string[] Images = ["icon.png", "crosshair.png", "scope.png"];

    internal static PackKind? KindOf(string folder) => folder switch
    {
        "CustomWeapons" => PackKind.Weapon,
        "CustomCustomization" => PackKind.Cosmetic,
        "CustomNPCs" => PackKind.NPC,
        "NullFrame/Props" => PackKind.Prop,
        _ => null
    };

    internal static string Folder(PackKind kind) => kind switch
    {
        PackKind.Weapon => "CustomWeapons",
        PackKind.Cosmetic => "CustomCustomization",
        PackKind.Prop => "NullFrame/Props",
        _ => "CustomNPCs"
    };

    internal static bool SafeFolder(string name) =>
        name is { Length: > 0 and <= 64 } &&
        name.Trim() == name &&
        !name.EndsWith('.') &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !Reserved.Contains(name.Split('.')[0].ToUpperInvariant());

    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    internal static string Definition(PackKind kind) => kind switch
    {
        PackKind.Weapon => "weapon.json",
        PackKind.Cosmetic => "customization.json",
        PackKind.Prop => "prop.json",
        _ => "npc.json"
    };

    internal static string[] Allowed(PackKind kind) => kind switch
    {
        PackKind.Weapon => ["bundle", "weapon.json", "icon.png", "crosshair.png", "scope.png"],
        PackKind.Cosmetic => ["bundle", "customization.json"],
        PackKind.Prop => ["bundle", "prop.json"],
        _ => ["bundle", "npc.json", "icon.png"]
    };

    internal static bool KnownName(string name) =>
        name is "bundle" or "weapon.json" or "customization.json" or "npc.json" or "prop.json" || Images.Contains(name);

    internal static long Limit(string name) =>
        name == "bundle"
            ? BundleLimit
            : name.EndsWith(".json", StringComparison.Ordinal) ? DefinitionLimit : ImageLimit;

    internal static long Limit(PackKind kind, string name)
    {
        if (kind != PackKind.Prop)
        {
            return Limit(name);
        }

        return name == "bundle" ? PropPack.BundleLimit : PropPack.DefinitionLimit;
    }

    internal static string Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using SHA256 algorithm = SHA256.Create();
        return Convert.ToHexString(algorithm.ComputeHash(stream));
    }

    internal static string Check(PackKind kind, string directory, string expectedHash)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
        {
            return "The pack folder is a link.";
        }

        string[] allowed = Allowed(kind);
        foreach (string path in Directory.EnumerateFileSystemEntries(directory))
        {
            string name = Path.GetFileName(path);
            if (!allowed.Contains(name)
                || (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                return "Unexpected file in the pack: " + name;
            }

            if (new FileInfo(path).Length > Limit(kind, name))
            {
                return name + " is larger than allowed.";
            }
        }

        if (kind == PackKind.Prop)
        {
            PropPackSource prop;
            try
            {
                prop = PropPack.Read(directory, downloaded: true);
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                return exception.Message;
            }

            return prop.Asset.Hash == expectedHash
                ? InspectProp(prop.Bundle)
                : "The files do not match the prop pack the host advertised.";
        }

        string definition = Path.Combine(directory, Definition(kind));
        if (!File.Exists(definition))
        {
            return "The pack has no " + Definition(kind) + ".";
        }

        string json = File.ReadAllText(definition);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Definition(kind) + " is not a JSON object.";
            }
        }
        catch (JsonException)
        {
            return Definition(kind) + " is not valid JSON.";
        }

        string bundle = Path.Combine(directory, "bundle");
        bool hasBundle = File.Exists(bundle);

        if (!ContentHashMatches(kind, json, hasBundle ? bundle : null, expectedHash, out bool usesBundle))
        {
            return "The files do not match the pack the host advertised.";
        }

        if (!usesBundle && hasBundle)
        {
            return "The pack contains a bundle it does not use.";
        }

        if (usesBundle)
        {
            BundleReport report = BundleInspector.Inspect(File.ReadAllBytes(bundle), kind);
            if (!report.Passed)
            {
                return report.Problems[0];
            }
        }

        foreach (string image in Images.Select(name => Path.Combine(directory, name)).Where(File.Exists))
        {
            if (!ImageDimensions.Allowed(File.ReadAllBytes(image)))
            {
                return Path.GetFileName(image) + " is not a PNG/JPEG up to 2048 × 2048.";
            }
        }

        return null;
    }

    internal static string InspectProp(string path)
    {
        BundleReport report = BundleInspector.Inspect(File.ReadAllBytes(path), PackKind.Prop);
        return report.Passed ? null : report.Problems[0];
    }

    internal static string ContentHash(string bundleHash, string json) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(bundleHash + "\n" + json.Replace("\r\n", "\n"))));

    private static bool ContentHashMatches(
        PackKind kind,
        string json,
        string bundle,
        string expected,
        out bool usesBundle)
    {
        usesBundle = bundle != null;
        if (kind == PackKind.NPC)
        {
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Encoding.UTF8.GetBytes(json));

            if (Convert.ToHexString(hash.GetCurrentHash()) == expected)
            {
                usesBundle = false;
                return true;
            }

            if (bundle == null)
            {
                return false;
            }

            hash.AppendData(File.ReadAllBytes(bundle));
            return Convert.ToHexString(hash.GetHashAndReset()) == expected;
        }

        if (bundle == null)
        {
            return false;
        }

        string bundleHash = Sha256(bundle);
        return ContentHash(bundleHash, json) == expected;
    }
}
