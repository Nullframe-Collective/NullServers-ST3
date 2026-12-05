using System.Text.Json;
using MelonLoader;
using MelonLoader.Utils;
using NullServers.Customization;
using NullServers.Network;
using Tomlet;
using Tomlet.Exceptions;
using Tomlet.Models;
using UnityEngine;

namespace NullServers.Additional;

internal static class ClientPreferences
{
    private sealed class EnhancedSettings
    {
        public bool FixBrokenHats { get; set; } = true;
        public string ShowInfoButton { get; set; } = "F10";
        public string ReturnToMenuButton { get; set; } = "F9";
    }

    private const string FlashlightKey = "NullServers.Flashlight";
    private static readonly EnhancedSettings Previous = ReadEnhancedSettings();

    private static readonly ClientConfig Configuration = LoadConfiguration(
        MelonEnvironment.UserDataDirectory,
        Previous);

    private static readonly MelonPreferences_Entry<bool> RepairHats = MelonPreferences.CreateCategory("NullServers")
        .CreateEntry("FixBrokenHats", Previous.FixBrokenHats);

    internal static bool FixBrokenHats => RepairHats.Value;
    internal static int MaxFPS => Configuration.MaxFPS;
    internal static KeyCode ShowInfoKey { get; } = ReadKey(Configuration.ShowInfoButton, KeyCode.F10);
    internal static KeyCode ReturnKey { get; } = ReadKey(Configuration.ReturnToMenuButton, KeyCode.F9);

    internal static FlashlightSettings Flashlight { get; private set; } =
        JsonPacket.Read<FlashlightSettings>(PlayerPrefs.GetString(FlashlightKey, ""), 512)?.Normalize() ?? new();

    internal static void SaveFlashlight(FlashlightSettings settings)
    {
        settings = settings.Normalize();
        PlayerPrefs.SetString(FlashlightKey, JsonSerializer.Serialize(settings));
        PlayerPrefs.Save();
        Flashlight = settings;
    }

    private static KeyCode ReadKey(string value, KeyCode fallback) =>
        Enum.TryParse(value, true, out KeyCode key) && Enum.IsDefined(key) ? key : fallback;

    private static ClientConfig LoadConfiguration(string userData, EnhancedSettings previous)
    {
        string path = Path.Combine(userData, "NullFrame", "NullframeConfig.json");
        ClientConfig configuration = new();

        try
        {
            if (File.Exists(path))
            {
                return ReadConfiguration(path);
            }

            configuration = ImportBindings(Path.Combine(userData, "MelonPreferences.cfg"), previous);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                File.WriteAllText(staging, JsonSerializer.Serialize(configuration, ClientConfig.JsonOptions));
                File.Move(staging, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                return ReadConfiguration(path);
            }
            finally
            {
                if (File.Exists(staging))
                {
                    File.Delete(staging);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            MelonLogger.Warning("Could not load NullframeConfig.json. " + exception.Message);
            return new ClientConfig(MaxFPS: -1);
        }

        return configuration;
    }

    private static ClientConfig ReadConfiguration(string path)
    {
        ClientConfig configuration = ClientConfig.Parse(File.ReadAllText(path), out string migrated);
        if (migrated == null)
        {
            return configuration;
        }

        string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(staging, migrated);
            File.Move(staging, path, true);
        }
        finally
        {
            if (File.Exists(staging))
            {
                File.Delete(staging);
            }
        }

        return configuration;
    }

    private static ClientConfig ImportBindings(string path, EnhancedSettings previous)
    {
        string info = previous.ShowInfoButton;
        string exit = previous.ReturnToMenuButton;

        if (File.Exists(path))
        {
            try
            {
                var document = TomlParser.ParseFile(path);
                if (document.TryGetValue("NullServers", out var category) && category is TomlTable table)
                {
                    if (table.TryGetValue("ShowInfoButton", out var infoValue) && infoValue is TomlString infoKey)
                    {
                        info = infoKey.Value;
                    }

                    if (table.TryGetValue("ReturnToMenuButton", out var exitValue) && exitValue is TomlString exitKey)
                    {
                        exit = exitKey.Value;
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TomlException)
            {
                MelonLogger.Warning("Could not import shortcut keys from MelonPreferences.cfg. " + exception.Message);
            }
        }

        return new ClientConfig(ReadKey(info, KeyCode.F10).ToString(), ReadKey(exit, KeyCode.F9).ToString());
    }

    private static EnhancedSettings ReadEnhancedSettings()
    {
        string path = Path.Combine(MelonEnvironment.UserDataDirectory, "EnhancedPlus", "Config.json");
        if (!File.Exists(path))
        {
            return new EnhancedSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<EnhancedSettings>(File.ReadAllText(path)) ?? new EnhancedSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new EnhancedSettings();
        }
    }
}
