using System.Text.Json;
using System.Text.Json.Nodes;

namespace NullServers.Additional;

internal sealed record ClientConfig(
    string ShowInfoButton = "F10",
    string ReturnToMenuButton = "F9",
    int MaxFPS = 0)
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    internal static ClientConfig Parse(string json, out string migrated)
    {
        migrated = null;
        JsonObject document = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Expected a JSON object.");
        ClientConfig configuration = document.Deserialize<ClientConfig>(JsonOptions)
            ?? throw new JsonException("Expected configuration.");
        if (configuration.MaxFPS < -1)
        {
            configuration = configuration with
            {
                MaxFPS = -1
            };
        }

        bool changed = false;
        if (!Has(document, nameof(MaxFPS)))
        {
            document[nameof(MaxFPS)] = configuration.MaxFPS;
            changed = true;
        }

        string legacyRelay = document.Select(value => value.Key)
            .FirstOrDefault(key => string.Equals(key, "CustomRelay", StringComparison.OrdinalIgnoreCase));
        if (legacyRelay != null)
        {
            document.Remove(legacyRelay);
            changed = true;
        }

        if (changed)
        {
            migrated = document.ToJsonString(JsonOptions);
        }

        return configuration;
    }

    private static bool Has(JsonObject document, string name)
    {
        return document.Any(value => string.Equals(value.Key, name, StringComparison.OrdinalIgnoreCase));
    }
}
