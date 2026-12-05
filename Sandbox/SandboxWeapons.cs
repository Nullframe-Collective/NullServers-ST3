using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace NullServers.Sandbox;

internal static class SandboxWeapons
{
    internal sealed record Entry(Volume Volume, int Category, int Option, string Resource, string Name, Sprite Image = null);

    internal static int Category(Volume volume)
    {
        if (!volume || volume.Categories == null)
        {
            return -1;
        }

        for (int index = 0; index < volume.Categories.Count; index++)
        {
            if (volume.Categories[index].isWeapon && !volume.Categories[index].hostOnly)
            {
                return index;
            }
        }

        return -1;
    }

    internal static void Configure(Volume volume)
    {
        if (!volume || volume.Categories == null)
        {
            return;
        }

        GameObject prefab = Resources.Load<GameObject>("NetworkPlayer2");
        WeaponManager manager = prefab
            ? prefab.GetComponentInChildren(Il2CppType.Of<WeaponManager>(), true)?.Cast<WeaponManager>()
            : null;
        if (!manager)
        {
            return;
        }

        string[] tools = manager.GetComponentsInChildren<WeaponScript>(true).Select(weapon => weapon.name)
            .Where(name => name is "Flashlight" or "FlashlightClassic" or "Torch" or "Camera").Distinct().ToArray();
        foreach (var category in volume.Categories.ToArray().Where(category => category.isWeapon
            && category.options != null))
        {
            HashSet<string> names = category.options.ToArray()
                .Select(option => (string)option.optionName)
                .ToHashSet(StringComparer.Ordinal);
            foreach (string name in tools)
            {
                if (!names.Add(name))
                {
                    continue;
                }

                category.options.Add(new Volume.option { optionName = name, resourcePath = "" });
            }
        }
    }

    internal static IEnumerable<Entry> Entries(IEnumerable<Volume> volumes)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (Volume volume in volumes)
        {
            if (!volume || volume.Categories == null)
            {
                continue;
            }

            for (int category = 0; category < volume.Categories.Count; category++)
            {
                var group = volume.Categories[category];
                if (!group.isWeapon || group.hostOnly || group.options == null)
                {
                    continue;
                }

                for (int index = 0; index < group.options.Count; index++)
                {
                    var option = group.options[index];
                    string resource = option == null ? null : (string)option.optionName;
                    if (resource is not { Length: > 0 and <= 192 } || !seen.Add(resource))
                    {
                        continue;
                    }

                    yield return new Entry(volume, category, index, resource, resource == "FlashlightClassic"
                        ? "Classic flashlight"
                        : resource, option.image);
                }
            }
        }
    }
}
