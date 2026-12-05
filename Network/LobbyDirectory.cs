using System.Text.Json;
using NullServers.Room;

namespace NullServers.Network;

internal enum LobbyGroup
{
    Nullframe,
    ZeoWorks
}

internal sealed record LobbyRoom(string Id, string Name, string Data, int Players, int Capacity, bool Visible)
{
    internal LobbyGroup Group { get; init; }
    internal string DisplayName { get; init; }
    internal string Mode { get; init; }
    internal string Map { get; init; }
    internal string Host { get; init; }
    internal bool Open { get; init; }
    internal bool Guests { get; init; }
    internal bool Joinable => Open && Players < Capacity && Capacity <= (Group == LobbyGroup.Nullframe ? 50 : 12);
}

internal sealed class LobbyDirectory
{
    private readonly Dictionary<LobbyGroup, LobbyRoom[]> _groups = new();
    private readonly Dictionary<LobbyGroup, string> _errors = new();
    private readonly Dictionary<LobbyGroup, int> _players = new();
    private readonly HashSet<LobbyGroup> _ready = new();
    private LobbyRoom[] _rooms = Array.Empty<LobbyRoom>();

    internal IReadOnlyList<LobbyRoom> Rooms => _rooms;
    internal int Revision { get; private set; }
    internal int Responses { get; private set; }
    internal bool Ready => _ready.Count > 0;

    internal bool IsReady(LobbyGroup group) => _ready.Contains(group);

    internal string Error(LobbyGroup group) => _errors.GetValueOrDefault(group);

    internal void Clear()
    {
        _groups.Clear();
        _errors.Clear();
        _players.Clear();
        _ready.Clear();
        _rooms = Array.Empty<LobbyRoom>();
        Revision++;
    }

    internal void Fail(LobbyGroup group, string error)
    {
        bool changed = Error(group) != error || _groups.ContainsKey(group) || _ready.Contains(group);
        _errors[group] = error;
        _groups.Remove(group);
        _players.Remove(group);
        _ready.Remove(group);
        if (changed)
        {
            Publish();
        }
    }

    internal void Replace(
        LobbyGroup source,
        IEnumerable<LobbyRoom> rooms,
        string officialVersion,
        int? players = null)
    {
        List<LobbyRoom> accepted = new();
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);

        foreach (LobbyRoom room in rooms.Take(4096))
        {
            if (room == null || !room.Visible || string.IsNullOrWhiteSpace(room.Id) || room.Id.Length > 64 ||
                room.Name == null || room.Name.Length > 256 || room.Data is not { Length: > 0 and <= 4096 } ||
                room.Capacity is < 1 or > 50 || room.Players < 0 || room.Players > room.Capacity || !ids.Add(room.Id))
            {
                continue;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(room.Data);
                JsonElement data = document.RootElement;
                string version = Text(data, "Version");
                LobbyGroup group = source;
                if (version != (group == LobbyGroup.Nullframe ? "S3-NC" : officialVersion))
                {
                    continue;
                }

                string name = group == LobbyGroup.Nullframe ? RoomName.ReadDisplay(room.Data, room.Name) : room.Name;
                string mode = Text(data, "GameMode") ?? "Unknown";
                string title = mode switch
                {
                    "SBX" => "Sandbox",
                    "DM" => "Deathmatch",
                    "TDM" => "Team Deathmatch",
                    "INF" => "Infection",
                    "COOP" => "Co-op",
                    "SUR" => "Survival",
                    "VS" => "Versus",
                    "COL" => "Collect",
                    _ => mode
                };
                if (group == LobbyGroup.Nullframe && data.TryGetProperty("CustomMode", out JsonElement custom) &&
                    Text(custom, "Name") is { Length: > 0 and <= 80 } customName)
                {
                    title = customName;
                }

                bool open = data.TryGetProperty("IsOpen", out JsonElement entry)
                    && entry.ValueKind == JsonValueKind.True;
                bool guests = group == LobbyGroup.Nullframe && data.TryGetProperty("Guests", out JsonElement allowed)
                    && allowed.ValueKind == JsonValueKind.True;
                string host = ChatHistory.Plain(Text(data, "HostName"), 48).Trim();
                accepted.Add(room with
                {
                    Group = group,
                    DisplayName = name,
                    Mode = guests ? title + " · Guests" : title,
                    Guests = guests,
                    Map = Text(data, "MapName") ?? "Unknown",
                    Host = host.Length > 0 ? host : null,
                    Open = open
                });
            }
            catch (JsonException) { }
        }

        LobbyRoom[] next = accepted.OrderBy(room => room.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(room => room.Id, StringComparer.Ordinal).ToArray();
        bool changed = !_ready.Contains(source)
            || _errors.ContainsKey(source)
            || !_groups.TryGetValue(source, out LobbyRoom[] previous)
            || !previous.SequenceEqual(next)
            || _players.GetValueOrDefault(source, -1) != (players ?? -1);
        _groups[source] = next;
        _errors.Remove(source);
        _ready.Add(source);
        if (players is { } total)
        {
            _players[source] = total;
        }
        else
        {
            _players.Remove(source);
        }

        if (changed)
        {
            Publish();
        }

        Responses++;
    }

    private void Publish()
    {
        _rooms = _groups.OrderBy(group => group.Key).SelectMany(group => group.Value).ToArray();
        Revision++;
    }

    private static string Text(JsonElement root, string name) => root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty(
            name,
            out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal IEnumerable<LobbyRoom> Group(
        LobbyGroup group,
        string search = null) => _rooms.Where(room => room.Group == group &&
        (string.IsNullOrWhiteSpace(search) || new[] { room.DisplayName, room.Id, room.Mode, room.Map }
            .Any(value => value.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))));

    internal int Players(LobbyGroup group) => _players.TryGetValue(group, out int total)
        ? total
        : _rooms.Where(room => room.Group == group).Sum(room => room.Players);

    internal LobbyRoom[] Find(string value) => _rooms.Where(room => string.Equals(
        room.Id,
        value?.Trim(),
        StringComparison.OrdinalIgnoreCase) ||
        string.Equals(room.Name, value?.Trim(), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(room.DisplayName, value?.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
}
