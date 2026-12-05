using NullServers.Network;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed class RoomMedia
{
    private sealed class Device : IDisposable
    {
        internal BuildingObject State;
        internal GameObject Root;
        internal GameObject Screen;
        internal GameObject Lens;
        internal MediaDevice Kind;
        internal RenderTexture Texture;
        internal Camera Camera;
        internal Material Material;
        internal Renderer Renderer;
        internal float NextRender;
        internal float PreviewUntil;

        public void Dispose()
        {
            if (Camera)
            {
                Camera.targetTexture = null;
            }

            if (Lens)
            {
                Object.Destroy(Lens);
            }

            if (Screen)
            {
                Object.Destroy(Screen);
            }

            if (Texture)
            {
                Texture.Release();
                Object.Destroy(Texture);
            }

            if (Material)
            {
                Object.Destroy(Material);
            }
        }
    }

    private readonly Dictionary<int, Device> _devices = new();

    internal RoomMedia(SandboxWorld world)
    {
    }

    internal IEnumerable<(int Id, string Name)> Cameras => _devices.Values.Where(device => device.Kind == MediaDevice.Camera
        && device.Root)
        .OrderBy(device => device.State.Id).Select(device => (device.State.Id, "Camera #" + device.State.Id));

    internal Texture Preview(int id)
    {
        if (!_devices.TryGetValue(id, out var device))
        {
            return Texture2D.blackTexture;
        }

        if (device.Kind == MediaDevice.Monitor)
        {
            id = device.State.Media?.Source ?? 0;
            if (id == 0)
            {
                id = FirstCamera();
            }

            if (!_devices.TryGetValue(id, out device) || device.Kind != MediaDevice.Camera)
            {
                return Texture2D.blackTexture;
            }
        }

        device.PreviewUntil = Time.unscaledTime + 0.3f;
        return device.Texture ? device.Texture : Texture2D.blackTexture;
    }

    internal void Apply(BuildingObject state, GameObject root)
    {
        MediaDevice kind = MediaSettings.Kind(state.Asset);
        if (kind == MediaDevice.None)
        {
            return;
        }

        if (!_devices.TryGetValue(state.Id, out var device))
        {
            int count = _devices.Values.Count(item => item.Kind == kind);
            if (count >= (kind == MediaDevice.Monitor ? 32 : 8))
            {
                return;
            }

            device = new Device { Root = root, Kind = kind };
            _devices[state.Id] = device;

            if (kind == MediaDevice.Camera)
            {
                MakeCamera(device);
            }
            else
            {
                MakeScreen(device);
            }
        }

        device.State = state;
    }

    private static void MakeCamera(Device device)
    {
        device.Lens = new GameObject("NullFrameMediaCamera");
        device.Lens.transform.SetParent(device.Root.transform, false);
        device.Lens.transform.localPosition = new Vector3(0f, 0.25f, 0.55f);
        device.Camera = device.Lens.AddComponent<Camera>();
        device.Camera.enabled = false;
        device.Camera.nearClipPlane = 0.05f;
        device.Camera.cullingMask = ~((1 << 9) | (1 << 5) | (1 << 20));
        device.Camera.clearFlags = CameraClearFlags.Skybox;
        device.Texture = new RenderTexture(640, 360, 16) { name = "NullFrameCameraOutput" };
        device.Texture.Create();
        device.Camera.targetTexture = device.Texture;
    }

    private static void MakeScreen(Device device)
    {
        Shader shader = Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
        if (!shader)
        {
            return;
        }

        device.Material = new Material(shader);
        device.Material.color = Color.white;
        device.Material.mainTexture = Texture2D.blackTexture;
        device.Screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        device.Screen.name = "NullFrameMediaScreen";
        device.Screen.layer = 20;
        Collider collider = device.Screen.GetComponent<Collider>();

        if (collider)
        {
            collider.enabled = false;
            Object.Destroy(collider);
        }

        device.Screen.transform.SetParent(device.Root.transform, false);
        device.Screen.transform.localPosition = new Vector3(0f, 0.25f, -0.076f);
        device.Screen.transform.localScale = new Vector3(1.44f, 0.86f, 1f);
        device.Renderer = device.Screen.GetComponent<Renderer>();
        device.Renderer.sharedMaterial = device.Material;
        device.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        device.Renderer.receiveShadows = false;
    }

    internal void Update()
    {
        foreach (int id in _devices.Where(pair => !pair.Value.Root).Select(pair => pair.Key).ToArray())
        {
            Remove(id);
        }

        int first = FirstCamera();
        int renders = 0;

        foreach (Device device in _devices.Values.OrderBy(device => device.NextRender))
        {
            MediaSettings settings = device.State.Media ?? new MediaSettings();
            if (device.Kind == MediaDevice.Camera)
            {
                device.Camera.fieldOfView = settings.Fov;
                device.Camera.farClipPlane = settings.Range;
                if (Time.unscaledTime < device.NextRender || renders >= 2)
                {
                    continue;
                }

                bool visible = device.PreviewUntil > Time.unscaledTime || _devices.Values.Any(monitor =>
                    monitor.Kind == MediaDevice.Monitor && monitor.Renderer && monitor.Renderer.isVisible && !monitor.State.Hidden &&
                    ((monitor.State.Media?.Source ?? 0) == 0
                        ? first == device.State.Id
                        : monitor.State.Media.Source == device.State.Id));
                if (!visible)
                {
                    continue;
                }

                device.Camera.Render();
                device.NextRender = Time.unscaledTime + 0.1f;
                renders++;
            }
            else if (device.Renderer)
            {
                device.Renderer.enabled = !device.State.Hidden;
                int source = settings.Source == 0 ? first : settings.Source;
                device.Material.mainTexture = _devices.TryGetValue(source, out var camera)
                    && camera.Kind == MediaDevice.Camera
                    && camera.Texture ? camera.Texture : Texture2D.blackTexture;
            }
        }
    }

    private int FirstCamera() => _devices.Values.Where(device => device.Kind == MediaDevice.Camera && device.Root)
        .Select(device => device.State.Id).OrderBy(id => id).FirstOrDefault();

    internal void Remove(int id)
    {
        if (_devices.Remove(id, out var device))
        {
            device.Dispose();
        }
    }

    internal void Clear()
    {
        foreach (Device device in _devices.Values)
        {
            device.Dispose();
        }

        _devices.Clear();
    }
}
