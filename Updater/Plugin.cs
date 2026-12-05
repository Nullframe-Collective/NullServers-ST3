using System.Security.Cryptography;
using System.Text.Json;
using MelonLoader;
using MelonLoader.Utils;
using NullRelay.Protocol;

[assembly: MelonInfo(typeof(NullUpdater.Plugin), "NullUpdater", "1.0.0", "Nullframe Collective")]
[assembly: MelonGame("ZeoWorks", "Slendytubbies 3")]

namespace NullUpdater;

public sealed class Plugin : MelonPlugin
{
    public static string StagingFolder => Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "Updates");

    public override void OnPreModsLoaded()
    {
        RemoveReplaced(MelonEnvironment.ModsDirectory);
        RemoveReplaced(MelonEnvironment.PluginsDirectory);

        string pending = Path.Combine(StagingFolder, "pending.json");
        if (!File.Exists(pending))
        {
            return;
        }

        List<UpdatePackage> packages;
        try
        {
            packages = JsonSerializer.Deserialize<List<UpdatePackage>>(File.ReadAllText(pending)) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            LoggerInstance.Warning("The staged update list could not be read: " + e.Message);
            Discard(pending);
            return;
        }

        string key = ServerKey();
        foreach (UpdatePackage package in packages.Take(UpdateQuery.MaxPackages))
        {
            Install(package, key);
        }

        Discard(pending);
    }

    private void Install(UpdatePackage package, string key)
    {
        string staged = Path.Combine(StagingFolder, package.Name + ".dll");
        try
        {
            if (!package.Verify(key))
            {
                LoggerInstance.Warning("Skipped " + package.Name + ": its signature does not match the Nullframe relay.");
                return;
            }

            byte[] data = File.ReadAllBytes(staged);
            if (data.Length != package.Size
                || !Convert.ToHexString(SHA256.HashData(data)).Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                LoggerInstance.Warning("Skipped " + package.Name + ": the downloaded file is damaged.");
                return;
            }

            string folder = package.Target == "Plugins" ? MelonEnvironment.PluginsDirectory : MelonEnvironment.ModsDirectory;
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, package.Name + ".dll");
            string replaced = target + ".old";
            if (File.Exists(target))
            {
                if (File.Exists(replaced))
                {
                    File.Delete(replaced);
                }

                File.Move(target, replaced);
            }

            File.WriteAllBytes(target, data);
            TryDelete(replaced);
            LoggerInstance.Msg("Updated " + package.Name + " to " + package.Version + ".");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LoggerInstance.Error("Could not install " + package.Name + ": " + e.Message);
        }
        finally
        {
            TryDelete(staged);
        }
    }

    private static string ServerKey()
    {
        try
        {
            string path = Path.Combine(MelonEnvironment.UserDataDirectory, "NullRelay", "Client.json");
            if (File.Exists(path))
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
                if (document.RootElement.TryGetProperty("ServerPublicKey", out JsonElement value)
                    && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } key)
                {
                    return key;
                }
            }
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
        }

        return NullRelay.Client.RelayTrust.PublicKey;
    }

    private static void RemoveReplaced(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (string file in Directory.GetFiles(folder, "*.dll.old"))
        {
            TryDelete(file);
        }
    }

    private static void Discard(string path) => TryDelete(path);

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
