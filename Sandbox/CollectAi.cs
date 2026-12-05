using Il2Cpp;
using Il2CppFishNet.Object;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed class CollectAi
{
    internal const int Limit = 500;
    internal const string Category = "Spawn Collect AI";

    private sealed record Entry(string Prefab, string Name, string Icon);

    private static readonly Entry[] Entries =
    [
        new("TinkyWinky", "Tinky Winky", "Tinky"),
        new("TinkyWinkyOld", "Tinky Winky (Classic)", "TinkyClassic"),
        new("Dipsy", "Dipsy", "Lake"),
        new("HeadlessDipsy", "Headless Dipsy", "Headless_Dipsy"),
        new("LaaLaaPhase1", "Laa-Laa (Phase 1)", "LaaLaa"),
        new("LaaLaa", "Laa-Laa", "LaaLaa2"),
        new("Po", "Po", "PoPhaseOne"),
        new("PoPhase1", "Po (Phase 2)", "PoPhaseTwo"),
        new("PoMutated", "Po (Mutated)", "Spider"),
        new("Newborn", "Newborn", "Newborn"),
        new("Crawler", "Crawler", "Crawler"),
        new("CaveTubby", "Cave Tubby", "Cave"),
        new("MountainTubby", "Mountain Tubby", "Mountain"),
        new("OrangeTubby", "Orange Tubby", "Orange"),
        new("BruteTubby", "Brute Tubby", "Brute"),
        new("BruteTubby1", "Brute Tubby (Variant)", "Brute"),
        new("WhiteTubby", "White Tubby", "Guardian_Inf"),
        new("GhostGirl", "Ghost Girl", "Ghost"),
        new("ShadowTubby", "Shadow Tubby", "Shadow"),
        new("Announcer", "Announcer", "Announcer"),
        new("TinkyTank", "Tinky Tank", "TinkyTank"),
        new("Imposter", "Imposter", "Imposter")
    ];

    private static CollectAi _instance;
    private readonly SandboxWorld _world;
    private readonly Dictionary<int, (NetworkObject Object, int Creator)> _spawned = new();

    internal CollectAi(SandboxWorld world)
    {
        _instance = this;
        _world = world;
    }

    internal static void Configure(Volume volume)
    {
        volume.NpcLimit = Limit;
        foreach (var existing in volume.Categories)
        {
            if (existing.catagoryName == Category)
            {
                return;
            }
        }

        Dictionary<string, Sprite> icons = new(StringComparer.OrdinalIgnoreCase);
        foreach (var source in volume.Categories)
        {
            if (source.options == null)
            {
                continue;
            }

            foreach (var option in source.options)
            {
                if (option.image)
                {
                    icons.TryAdd(option.image.name, option.image);
                }
            }
        }

        Volume.catagory category = new()
        {
            catagoryName = Category,
            tagName = "monster",
            teamID = 1,
            hostOnly = false,
            options = new Il2CppSystem.Collections.Generic.List<Volume.option>()
        };
        foreach (Entry entry in Entries)
        {
            category.options.Add(new Volume.option
            {
                optionName = entry.Name,
                resourcePath = "COOP/" + entry.Prefab,
                image = icons.GetValueOrDefault(entry.Icon)
            });
        }

        volume.Categories.Insert(Math.Min(2, volume.Categories.Count), category);
    }

    internal static bool BeforeSpawn(
        Volume volume,
        string resource,
        Vector3 position,
        Quaternion rotation,
        int team,
        int creator)
    {
        CollectAi instance = _instance;
        if (instance?._world.Active != true)
        {
            return true;
        }

        volume.NpcLimit = Limit;
        if (!Entries.Any(entry => string.Equals(resource, "COOP/" + entry.Prefab, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (!instance._world.IsHost
            || !volume.IsServerInitialized
            || GameObject.FindGameObjectsWithTag("monster").Length >= Limit)
        {
            return false;
        }

        foreach (int id in instance._spawned.Where(pair => !pair.Value.Object
            || !pair.Value.Object.IsSpawned).Select(pair => pair.Key).ToArray())
        {
            instance._spawned.Remove(id);
        }

        NetworkObject spawned = NetworkSpawner.Spawn(resource, position, rotation, null);
        if (spawned)
        {
            spawned.gameObject.tag = "monster";
            instance._world.Npcs.Execute(new SandboxCommand(PlayerCommand.NpcTeam, spawned.ObjectId, team));
            instance._spawned[spawned.ObjectId] = (spawned, creator < 0 ? instance._world.LocalId : creator);
        }

        return false;
    }

    internal static void AfterDestroyAll(Volume volume, bool all)
    {
        if (_instance?._world.Active == true && (volume.IsClientInitialized || volume.IsServerInitialized))
        {
            _instance._world.ClearCollect(all);
        }
    }

    internal string Clear(int sender, bool all)
    {
        if (all && !_world.Administrator(sender))
        {
            return "Only the host and trusted administrators can remove all AI.";
        }

        foreach (var pair in _spawned.ToArray())
        {
            NetworkObject npc = pair.Value.Object;
            if (!npc || !npc.IsSpawned)
            {
                _spawned.Remove(pair.Key);
                continue;
            }

            if (!all && pair.Value.Creator != sender)
            {
                continue;
            }

            NetworkSpawner.Despawn(npc.gameObject);
            _spawned.Remove(pair.Key);
        }

        return null;
    }
}
