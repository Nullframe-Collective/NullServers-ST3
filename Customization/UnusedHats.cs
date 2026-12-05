using Il2Cpp;
using NullServers.Additional;
using UnityEngine;

namespace NullServers.Customization;

internal static class UnusedHats
{
    private static readonly (int Id, string Name)[] Catalog =
    [
        (74, "Sean's Hat"), (23, "KnightHelmet"), (7, "Ushanka"), (15, "Fez"),
        (18, "HuntersHat"), (24, "LaserGlasses"), (25, "Mohawk"), (28, "PirateHat"),
        (29, "PoliceHat"), (30, "TopHat"), (71, "Pumpkin_03"), (72, "CowboyHat"), (73, "BowlerHat")
    ];

    internal static void RestoreCatalog(CharacterCustomization customization)
    {
        var hats = customization.Hats;
        if (hats == null)
        {
            return;
        }

        bool repair = ClientPreferences.FixBrokenHats;
        HashSet<int> present = new();
        foreach (CharacterCustomization.hat hat in hats)
        {
            if (hat != null)
            {
                present.Add(hat.hatID);
            }
        }

        foreach (var (id, name) in Catalog)
        {
            if ((!repair && id is 23 or 74) || !present.Add(id))
            {
                continue;
            }

            hats.Add(new CharacterCustomization.hat { hatID = id, hatName = name, hatPrice = 0 });
        }

        RepairVisuals(customization.HatRoot);
    }

    internal static void RepairVisuals(Transform root)
    {
        if (!ClientPreferences.FixBrokenHats || !root)
        {
            return;
        }

        foreach (Transform hat in root.GetComponentsInChildren<Transform>(true))
        {
            if (hat.name == "KnightHelmet" && hat.GetComponent<MeshRenderer>() is { } helmet && helmet)
            {
                helmet.enabled = true;
            }
            else if (hat.name == "Fire (1)")
            {
                foreach (ParticleSystem particles in hat.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (particles.transform != hat && particles.name != "Sparkles")
                    {
                        continue;
                    }

                    var emission = particles.emission;
                    emission.enabled = true;

                    ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
                    if (renderer)
                    {
                        renderer.enabled = true;
                    }

                    if (particles.transform != hat && !particles.gameObject.activeSelf)
                    {
                        particles.gameObject.SetActive(true);
                    }
                }
            }
        }
    }
}
