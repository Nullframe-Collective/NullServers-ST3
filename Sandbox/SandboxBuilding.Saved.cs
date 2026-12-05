using MelonLoader.Utils;
using NullServers.Content;
using NullServers.Network;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NullServers.Sandbox;

internal sealed partial class SandboxBuilding
{
    internal static string SaveDirectory => ContentFolders.PathFor(
        MelonEnvironment.UserDataDirectory,
        "SavedBuildings");
    internal static string CurrentMap => SceneManager.GetActiveScene().name;
    internal bool CanRestore => _world.Active && _world.IsHost && _world.Epoch != null;

    internal void SaveBuilding(string name)
    {
        name = name?.Trim();
        if (string.IsNullOrWhiteSpace(name)
            || name.Length > 64
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.EndsWith('.'))
        {
            throw new InvalidDataException("Enter a file name up to 64 characters without path symbols.");
        }

        Placed[] owned = _objects.Values.Where(item => item.Root && item.State.Owner == _world.LocalId)
            .OrderBy(item => item.State.Id).ToArray();
        if (owned.Length == 0)
        {
            throw new InvalidDataException("Place at least one prop of your own first.");
        }

        HashSet<int> ids = owned.Select(item => item.State.Id).ToHashSet();
        SavedProp[] props = owned.Select(item =>
        {
            BuildingObject state = item.State;
            Transform transform = item.Root.transform;
            Rigidbody body = item.Root.GetComponent<Rigidbody>();
            Point3 velocity = SandboxWorld.Point(Vector3.zero);
            Vector3 angular = Vector3.zero;
            if (state.Dynamic && body && _world.IsHost)
            {
                velocity = SandboxWorld.Point(body.velocity);
                angular = body.angularVelocity;
            }
            else if (state.Dynamic && item.Motion.TryVelocity(out var estimated))
            {
                velocity = new Point3(estimated.X, estimated.Y, estimated.Z);
            }

            state = state with
            {
                Position = SandboxWorld.Point(transform.position),
                Weld = ids.Contains(state.Weld) ? state.Weld : 0,
                Media = state.Media is { Source: > 0 } media && !ids.Contains(media.Source) ? media with
                {
                    Source = 0
                } : state.Media
            };
            return new SavedProp(
                state,
                SandboxWorld.Point(transform.eulerAngles),
                velocity,
                SandboxWorld.Point(angular));
        }).ToArray();

        Directory.CreateDirectory(SaveDirectory);
        string path = Path.Combine(SaveDirectory, name + ".xml");
        if (File.Exists(path))
        {
            throw new InvalidDataException("A saved building already has that name.");
        }

        string temporary = Path.Combine(SaveDirectory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (FileStream stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                new SavedBuilding(CurrentMap, props).Write(stream);
                if (stream.Length > SavedBuilding.MaxBytes)
                {
                    throw new InvalidDataException("The building exceeds the 4 MB file limit.");
                }
            }

            File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal string RestoreBuilding(SavedBuilding building)
    {
        if (building?.Valid != true)
        {
            return "This building contains invalid prop data.";
        }

        if (!CanRestore)
        {
            return "Only the host of a Nullframe room can spawn saved buildings.";
        }

        if (!string.Equals(building.Map, CurrentMap, StringComparison.Ordinal))
        {
            return "Open this building's map first.";
        }

        int owner = _world.LocalId;
        var existing = _objects.Values.Select(item => item.State).Concat(_pending.Values).ToArray();
        if (existing.Length + building.Props.Length > SandboxMessage.MaxObjects ||
            existing.Count(state => state.Owner == owner) + building.Props.Length > SandboxMessage.MaxObjectsPerPlayer)
        {
            return "There is not enough room for every prop in this building.";
        }

        var combined = existing.Concat(building.Props.Select(prop => prop.State)).ToArray();
        if (combined.Count(state => state.Dynamic) > 64)
        {
            return "This building would exceed the room limit of 64 physics props.";
        }

        if (combined.Count(state => MediaSettings.Kind(state.Asset) == MediaDevice.Camera) > 8 ||
            combined.Count(state => MediaSettings.Kind(state.Asset) == MediaDevice.Monitor) > 32)
        {
            return "This building would exceed the room limit of 8 cameras or 32 monitors.";
        }

        int next = _nextId;
        var ids = new Dictionary<int, int>();
        foreach (SavedProp prop in building.Props)
        {
            if (_world.Assets.Find(prop.State.Asset) == null)
            {
                return "Missing prop asset: " + prop.State.Asset;
            }

            if (!_world.CanShareProp(prop.State.Asset))
            {
                return UnsharedProp;
            }

            while (_objects.ContainsKey(next) || _pending.ContainsKey(next))
            {
                next = next % 999999 + 1;
            }

            ids.Add(prop.State.Id, next);
            next = next % 999999 + 1;
        }

        var changes = building.Props.ToDictionary(prop => ids[prop.State.Id], prop =>
        {
            BuildingObject state = prop.State;
            return state with
            {
                Id = ids[state.Id],
                Owner = owner,
                Revision = 1,
                Rotation = SandboxWorld.Rotation(Quaternion.Euler(SandboxWorld.Vector(prop.Euler))),
                Weld = ids.GetValueOrDefault(state.Weld),
                Media = state.Media == null ? null : state.Media with
                {
                    Source = ids.GetValueOrDefault(state.Media.Source)
                }
            };
        });

        string error = ValidateLights(owner, changes.Values.ToArray());
        if (error != null)
        {
            return error;
        }

        foreach (BuildingObject state in changes.Values)
        {
            error = ValidateWeld(owner, state, true, changes);
            if (error != null)
            {
                return error;
            }
        }

        bool spawned = false;
        try
        {
            foreach (BuildingObject state in changes.Values)
            {
                Apply(state);
                if (!_objects.ContainsKey(state.Id))
                {
                    return "Could not spawn prop: " + state.Asset;
                }
            }

            foreach (SavedProp prop in building.Props)
            {
                if (!prop.State.Dynamic)
                {
                    continue;
                }

                Rigidbody body = _objects[ids[prop.State.Id]].Root.GetComponent<Rigidbody>();
                if (!body)
                {
                    return "Could not restore physics for: " + prop.State.Asset;
                }

                body.velocity = SandboxWorld.Vector(prop.Velocity);
                body.angularVelocity = SandboxWorld.Vector(prop.AngularVelocity);
            }

            spawned = true;
        }
        finally
        {
            if (!spawned)
            {
                foreach (int id in changes.Keys)
                {
                    Remove(id);
                }
            }
        }

        _nextId = next;
        var peers = _world.Peers().ToArray();
        foreach (BuildingObject state in changes.Values)
        {
            SandboxMessage message = _world.Message(SandboxKind.Object) with
            {
                Object = state
            };
            foreach (var peer in peers)
            {
                _world.Queue(message, peer);
            }
        }

        return null;
    }
}
