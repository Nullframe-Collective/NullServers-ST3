using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Il2Cpp;
using Il2CppInterop.Runtime;
using MelonLoader.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal static class WeaponIcons
{
    internal const float Aspect = 2f;
    private const int Height = 128;
    private const int Width = (int)(Height * Aspect);
    private const int Layer = 30;
    private static readonly Dictionary<string, Texture2D> Icons = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Failed = new(StringComparer.Ordinal);
    private static readonly string[] HiddenParts = ["arm", "muzzle", "bullet", "shell"];
    private static readonly string[] HiddenMaterials = ["hand", "arm", "glove", "fur", "muzzle", "flashlighttexture", "shell"];

    private const int Revision = 1;
    private static readonly HashSet<string> Loaded = new(StringComparer.Ordinal);
    private static WeaponScript[] _sources = Array.Empty<WeaponScript>();
    private static float _sourcesAt = float.MinValue;

    private static string Folder => Path.Combine(MelonEnvironment.UserDataDirectory, "NullFrame", "WeaponIcons");

    internal static Texture2D Cached(string resource)
    {
        if (Icons.TryGetValue(resource, out var icon) && icon)
        {
            return icon;
        }

        if (!Loaded.Add(resource))
        {
            return null;
        }

        icon = Load(resource);
        if (icon)
        {
            Icons[resource] = icon;
        }

        return icon;
    }

    internal static bool Pending(string resource) => !Cached(resource) && !Failed.Contains(resource);

    internal static Texture2D Render(string resource)
    {
        Texture2D icon = Cached(resource);
        if (icon || Failed.Contains(resource))
        {
            return icon;
        }

        Stopwatch watch = Stopwatch.StartNew();
        try
        {
            icon = Capture(resource);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Il2CppInterop.Runtime.Il2CppException)
        {
            MelonLoader.MelonLogger.Msg("[WeaponIcons] " + resource + ": " + exception.Message);
            icon = null;
        }

        long captured = watch.ElapsedMilliseconds;
        if (icon)
        {
            Icons[resource] = icon;
            Save(resource, icon);
        }
        else
        {
            Failed.Add(resource);
        }

        MelonLoader.MelonLogger.Msg("[WeaponIcons] " + resource + ": capture " + captured + " ms, total "
            + watch.ElapsedMilliseconds + " ms");
        return icon;
    }

    private static string FilePath(string resource)
    {
        string key = resource + "|" + Application.version + "|" + Revision;
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(Folder, hash.Substring(0, 24) + ".png");
    }

    private static Texture2D Load(string resource)
    {
        try
        {
            string path = FilePath(resource);
            if (!File.Exists(path) || new FileInfo(path).Length > 512 * 1024)
            {
                return null;
            }

            Texture2D texture = new(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            if (ImageConversion.LoadImage(texture, File.ReadAllBytes(path), true) && texture.width == Width
                && texture.height == Height)
            {
                return texture;
            }

            Object.Destroy(texture);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static void Save(string resource, Texture2D icon)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(FilePath(resource), ImageConversion.EncodeToPNG(icon).ToArray());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static WeaponScript[] Sources()
    {
        if (Time.unscaledTime - _sourcesAt > 5f || _sources.Any(source => !source))
        {
            _sources = Resources.FindObjectsOfTypeAll<WeaponScript>().ToArray();
            _sourcesAt = Time.unscaledTime;
        }

        return _sources;
    }

    private static Texture2D Capture(string resource)
    {
        WeaponScript source = Sources()
            .Where(weapon => weapon && weapon.name == resource)
            .OrderBy(weapon => weapon.gameObject.scene.IsValid())
            .FirstOrDefault();
        if (!source)
        {
            return null;
        }

        GameObject root = new("NullFrameWeaponIcon");
        GameObject pose = null;
        List<Mesh> baked = new();
        List<Vector3> points = new();
        try
        {
            root.transform.SetPositionAndRotation(new Vector3(0f, -18000f, 0f), Quaternion.identity);
            root.layer = Layer;
            pose = SandboxAssets.CloneVisual(source.gameObject, "NullFrameWeaponPose");
            pose.transform.SetPositionAndRotation(new Vector3(0f, -19000f, 0f), Quaternion.identity);
            foreach (Transform node in pose.GetComponentsInChildren<Transform>(true))
            {
                node.gameObject.layer = Layer;
            }

            Pose(pose, resource);
            foreach (Renderer renderer in pose.GetComponentsInChildren<Renderer>(true))
            {
                Part(root.transform, pose.transform, renderer, baked, points, resource);
            }

            return Photograph(points);
        }
        finally
        {
            if (pose)
            {
                pose.SetActive(false);
                Object.Destroy(pose);
            }

            root.SetActive(false);
            Object.Destroy(root);
            foreach (Mesh mesh in baked)
            {
                Object.Destroy(mesh);
            }
        }
    }

    private static void Pose(GameObject pose, string resource)
    {
        foreach (Animator animator in pose.GetComponentsInChildren<Animator>(true))
        {
            animator.Rebind();
            animator.Update(0f);
        }

        foreach (Animation animation in pose.GetComponentsInChildren<Animation>(true))
        {
            List<AnimationState> states = new();
            var enumerator = animation.GetEnumerator();
            while (enumerator.MoveNext())
            {
                if (enumerator.Current?.TryCast<AnimationState>() is { } state && state.clip)
                {
                    states.Add(state);
                }
            }

            AnimationState chosen = states.FirstOrDefault(state => state.name.Contains("idle", StringComparison.OrdinalIgnoreCase))
                ?? states.FirstOrDefault(state => animation.clip && state.clip == animation.clip)
                ?? states.FirstOrDefault(state => Matches(state.name, ["draw", "take", "pull", "equip"]))
                ?? states.FirstOrDefault();
            if (chosen == null)
            {
                continue;
            }

            bool end = !chosen.name.Contains("idle", StringComparison.OrdinalIgnoreCase)
                && Matches(chosen.name, ["draw", "take", "pull", "equip"]);
            chosen.enabled = true;
            chosen.weight = 1f;
            chosen.time = end ? chosen.length : 0f;
            animation.Sample();
            chosen.enabled = false;
        }
    }

    private static bool Visible(Transform node, Transform origin)
    {
        for (; node && node != origin; node = node.parent)
        {
            if (!node.gameObject.activeSelf)
            {
                return false;
            }
        }

        return true;
    }

    private static bool Matches(string value, string[] words) =>
        words.Any(word => value.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static void Part(Transform root, Transform origin, Renderer renderer, List<Mesh> baked, List<Vector3> points,
        string resource)
    {
        if (!renderer.enabled || !Visible(renderer.transform, origin) || Matches(renderer.name, HiddenParts))
        {
            return;
        }

        Material[] materials = renderer.sharedMaterials;
        bool[] hidden = materials.Select(material => !material || Matches(material.name, HiddenMaterials)).ToArray();
        if (hidden.All(value => value))
        {
            return;
        }

        Mesh mesh;
        bool skinnedMesh = false;
        if (renderer.TryCast<SkinnedMeshRenderer>() is { } skinned)
        {
            if (!skinned.sharedMesh)
            {
                return;
            }

            mesh = new Mesh { name = "NullFrameWeaponIcon" };
            baked.Add(mesh);
            skinned.BakeMesh(mesh, true);
            for (int index = 0; index < mesh.subMeshCount && index < hidden.Length; index++)
            {
                if (hidden[index])
                {
                    mesh.SetTriangles(Array.Empty<int>(), index);
                }
            }

            skinnedMesh = true;
        }
        else if (renderer.TryCast<MeshRenderer>() && !hidden.Any(value => value))
        {
            mesh = renderer.GetComponent(Il2CppType.Of<MeshFilter>())?.Cast<MeshFilter>()?.sharedMesh;
        }
        else
        {
            return;
        }

        if (!mesh || mesh.vertexCount == 0)
        {
            return;
        }

        GameObject part = new("Part") { layer = Layer };
        Transform node = renderer.transform;
        part.transform.SetParent(root, false);
        part.transform.localPosition = origin.InverseTransformPoint(node.position);
        part.transform.localRotation = Quaternion.Inverse(origin.rotation) * node.rotation;
        Vector3 scale = node.lossyScale;
        Vector3 basis = origin.lossyScale;
        part.transform.localScale = skinnedMesh ? Vector3.one : new Vector3(
            scale.x / Mathf.Max(0.0001f, basis.x),
            scale.y / Mathf.Max(0.0001f, basis.y),
            scale.z / Mathf.Max(0.0001f, basis.z));
        part.AddComponent(Il2CppType.Of<MeshFilter>()).Cast<MeshFilter>().sharedMesh = mesh;
        MeshRenderer view = part.AddComponent(Il2CppType.Of<MeshRenderer>()).Cast<MeshRenderer>();
        view.sharedMaterials = materials;
        view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        view.receiveShadows = false;
        Collect(mesh, hidden, part.transform, view, points);
    }

    private static void Collect(Mesh mesh, bool[] hidden, Transform part, Renderer view, List<Vector3> points)
    {
        if (!mesh.isReadable)
        {
            Bounds bounds = view.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                points.Add(bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f,
                    (corner & 4) == 0 ? -1f : 1f)));
            }

            return;
        }

        Vector3[] vertices = mesh.vertices;
        bool[] used = new bool[vertices.Length];
        for (int index = 0; index < mesh.subMeshCount; index++)
        {
            if (index < hidden.Length && hidden[index])
            {
                continue;
            }

            foreach (int vertex in mesh.GetTriangles(index))
            {
                if (vertex >= 0 && vertex < used.Length)
                {
                    used[vertex] = true;
                }
            }
        }

        Matrix4x4 matrix = part.localToWorldMatrix;
        int step = Math.Max(1, vertices.Length / 6000);
        for (int index = 0; index < vertices.Length; index += step)
        {
            if (used[index])
            {
                points.Add(matrix.MultiplyPoint3x4(vertices[index]));
            }
        }
    }

    private static (Vector3 Length, Vector3 Up) Orientation(Vector3[] centered)
    {
        int stride = Math.Max(1, centered.Length / 600);
        Vector3[] sample = centered.Where((_, index) => index % stride == 0).ToArray();
        Vector3 view = Vector3.right;
        float thinnest = float.MaxValue;
        const int directions = 300;
        for (int index = 0; index < directions; index++)
        {
            float y = 1f - (index + 0.5f) / directions;
            float radius = Mathf.Sqrt(1f - y * y);
            float angle = index * 2.39996323f;
            Vector3 direction = new(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
            float spread = Spread(sample, direction);
            if (spread < thinnest)
            {
                thinnest = spread;
                view = direction;
            }
        }

        for (int pass = 0; pass < 3; pass++)
        {
            float step = 0.06f / (pass + 1);
            Vector3 a = Vector3.Cross(view, Mathf.Abs(view.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(view, a);
            Vector3 best = view;
            for (int x = -3; x <= 3; x++)
            {
                for (int y = -3; y <= 3; y++)
                {
                    Vector3 direction = (view + a * (x * step) + b * (y * step)).normalized;
                    float spread = Spread(sample, direction);
                    if (spread < thinnest)
                    {
                        thinnest = spread;
                        best = direction;
                    }
                }
            }

            view = best;
        }

        Vector3 first = Vector3.Cross(view, Mathf.Abs(view.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 second = Vector3.Cross(view, first);
        Vector3 length = first;
        float area = float.MaxValue;
        for (int degree = 0; degree < 180; degree += 2)
        {
            float radians = degree * Mathf.Deg2Rad;
            Vector3 along = first * Mathf.Cos(radians) + second * Mathf.Sin(radians);
            Vector3 across = Vector3.Cross(view, along);
            float width = Spread(sample, along);
            float height = Spread(sample, across);
            if (width * height < area - 1e-9f)
            {
                area = width * height;
                length = width >= height ? along : across;
            }
        }

        return (length, Vector3.Cross(view, length).normalized);
    }

    private static float Spread(Vector3[] centered, Vector3 axis)
    {
        float min = float.MaxValue;
        float max = float.MinValue;
        foreach (Vector3 point in centered)
        {
            float value = Vector3.Dot(point, axis);
            min = Mathf.Min(min, value);
            max = Mathf.Max(max, value);
        }

        return max - min;
    }

    private static Texture2D Photograph(List<Vector3> points)
    {
        if (points.Count < 3)
        {
            return null;
        }

        Vector3 mean = Vector3.zero;
        foreach (Vector3 point in points)
        {
            mean += point;
        }

        mean /= points.Count;
        float[] distances = points.Select(point => (point - mean).sqrMagnitude).OrderBy(value => value).ToArray();
        float limit = distances[distances.Length / 2] * 9f;
        Vector3[] kept = points.Where(point => (point - mean).sqrMagnitude <= limit).ToArray();
        if (kept.Length >= 3)
        {
            mean = Vector3.zero;
            foreach (Vector3 point in kept)
            {
                mean += point;
            }

            mean /= kept.Length;
        }
        else
        {
            kept = points.ToArray();
        }

        Vector3[] centered = kept.Select(point => point - mean).ToArray();
        (Vector3 length, Vector3 up) = Orientation(centered);
        if (Vector3.Dot(length, Vector3.forward) < 0f)
        {
            length = -length;
        }

        if (Vector3.Dot(up, Vector3.up) < 0f)
        {
            up = -up;
        }

        if (Spread(centered, length) < Spread(centered, up) * 1.3f)
        {
            length = Vector3.forward;
            up = Vector3.up;
        }

        Vector3 view = Vector3.Cross(length, up).normalized;
        Vector3 min = Vector3.one * float.MaxValue;
        Vector3 max = Vector3.one * float.MinValue;
        foreach (Vector3 point in centered)
        {
            Vector3 local = new(Vector3.Dot(point, length), Vector3.Dot(point, up), Vector3.Dot(point, view));
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }

        Vector3 middle = (min + max) * 0.5f;
        Vector3 center = mean + length * middle.x + up * middle.y + view * middle.z;
        Vector3 size = max - min;

        GameObject cameraObject = new("NullFrameWeaponCamera");
        GameObject lightObject = new("NullFrameWeaponLight");
        GameObject fillObject = new("NullFrameWeaponFill");
        RenderTexture texture = new(Width, Height, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        RenderTexture previous = RenderTexture.active;

        try
        {
            float radius = Mathf.Max(0.05f, size.magnitude * 0.5f);

            Camera camera = cameraObject.AddComponent(Il2CppType.Of<Camera>()).Cast<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << Layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(0.01f, Mathf.Max(size.y * 0.5f, size.x * 0.5f / Aspect) * 1.1f);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = radius * 8f + 2f;
            camera.transform.SetPositionAndRotation(center - view * (radius * 4f + 1f), Quaternion.LookRotation(view, up));

            Light light = lightObject.AddComponent(Il2CppType.Of<Light>()).Cast<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.3f;
            light.cullingMask = 1 << Layer;
            light.transform.rotation = Quaternion.LookRotation(view - up * 0.6f + length * 0.4f);

            Light fill = fillObject.AddComponent(Il2CppType.Of<Light>()).Cast<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.7f;
            fill.cullingMask = 1 << Layer;
            fill.transform.rotation = Quaternion.LookRotation(view + up * 0.3f - length * 0.6f);

            texture.Create();
            camera.targetTexture = texture;
            camera.aspect = Aspect;
            camera.Render();
            RenderTexture.active = texture;

            Texture2D icon = new(Width, Height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            icon.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            icon.Apply();
            camera.targetTexture = null;
            return icon;
        }
        finally
        {
            RenderTexture.active = previous;
            texture.Release();
            Object.Destroy(texture);
            lightObject.SetActive(false);
            fillObject.SetActive(false);
            Object.Destroy(cameraObject);
            Object.Destroy(lightObject);
            Object.Destroy(fillObject);
        }
    }
}
