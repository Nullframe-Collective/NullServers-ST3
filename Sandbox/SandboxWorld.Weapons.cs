using NullServers.Network;
using NullServers.Players;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed partial class SandboxWorld
{
    private string GrantWeapon(int sender, SandboxCommand command)
    {
        if (command.Value is not (0f or 1f) || string.IsNullOrEmpty(command.Text) ||
            !SandboxWeapons.Entries(Volumes).Any(entry => entry.Resource == command.Text))
        {
            return "Choose a weapon available in the host's console.";
        }

        if (command.Value == 0f)
        {
            string error = TargetError(sender, command, out var target);
            if (error != null)
            {
                return error;
            }

            CommandTo(target, command);
            return null;
        }

        int granted = 0;
        foreach (RoomPlayer player in Players)
        {
            SandboxCommand request = command with
            {
                Target = player.Id,
                Value = 0f
            };
            if (TargetError(sender, request, out var target) != null)
            {
                continue;
            }

            CommandTo(target, request);
            granted++;
        }

        return granted > 0 ? null : "No eligible players are connected.";
    }

    private void GrantLocalWeapon(string resource)
    {
        SandboxWeapons.Entry entry = SandboxWeapons.Entries(Volumes).FirstOrDefault(value => value.Resource == resource);
        if (entry == null)
        {
            SetStatus("This weapon is not available on this client.");
            return;
        }

        if (!GameObject.FindWithTag("WeaponManager"))
        {
            SetStatus("Spawn as a player before receiving weapons.");
            return;
        }

        entry.Volume.NECAGEEFDJC(entry.Category, entry.Option);
        SetStatus("Weapon granted: " + entry.Name);
    }
}
