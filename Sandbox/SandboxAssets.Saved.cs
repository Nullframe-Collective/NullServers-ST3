using NullServers.Network;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed partial class SandboxAssets
{
    internal Texture2D BuildingPreview(SavedBuilding building)
    {
        GameObject root = new("NullFrameBuildingPreview");
        root.transform.position = new Vector3(0f, -18000f, 0f);
        Vector3 origin = SandboxWorld.Vector(building.Props[0].State.Position);
        int count = Mathf.Min(64, building.Props.Length);

        try
        {
            MaterialPropertyBlock tint = new();
            bool hasModels = false;
            for (int index = 0; index < count; index++)
            {
                SavedProp prop = building.Props[index * building.Props.Length / count];
                if (prop.State.Hidden)
                {
                    continue;
                }

                GameObject model = Create(prop.State.Asset, false);
                if (!model)
                {
                    continue;
                }

                hasModels = true;
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = SandboxWorld.Vector(prop.State.Position) - origin;
                model.transform.localRotation = Quaternion.Euler(SandboxWorld.Vector(prop.Euler));
                model.transform.localScale = Vector3.Scale(
                    model.transform.localScale,
                    SandboxWorld.Vector(prop.State.Scale));

                ColorUtility.TryParseHtmlString(prop.State.Color, out Color color);
                tint.SetColor("_Color", color);
                tint.SetColor("_BaseColor", color);
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.SetPropertyBlock(tint);
                }
            }

            return hasModels ? Photograph(root) : null;
        }
        finally
        {
            root.SetActive(false);
            Object.Destroy(root);
        }
    }
}
