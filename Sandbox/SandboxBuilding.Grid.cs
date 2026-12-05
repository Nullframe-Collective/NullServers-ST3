using NullServers.Network;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed partial class SandboxBuilding
{
    internal bool ShowGrid { get; set; } = true;

    private GameObject _gridRoot;
    private Mesh _gridMesh;
    private Material _gridMaterial;
    private float _gridStep;
    private Vector3 _gridPoint;
    private Vector3 _gridNormal;
    private bool _gridSurface;

    private void UpdateGrid()
    {
        bool ready = _world.Active
            && _world.Hands.UsingTool
            && Cursor.lockState == CursorLockMode.Locked
            && !UI.PhotoMode.Hidden;
        if (ready && InputAllowed() && _world.Hands.Holding <= 0)
        {
            if (Input.GetKeyDown(KeyCode.F6))
            {
                int direction = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1;
                int count = Enum.GetValues<HandTool>().Length;
                HandTool next = (HandTool)(((int)Tool + count + direction) % count);
                BeginSelection();
                Tool = next;
                _world.SetStatus("Hand tool: " + Tool + " (F6 / Shift+F6)");
            }

            if (Input.GetKeyDown(KeyCode.F7))
            {
                ShowGrid = !ShowGrid;
            }
        }

        Camera camera = Camera.main;
        bool preview = _draft != null && !_editing && _gridSurface;
        Vector3 point = _gridPoint;
        Vector3 normal = _gridNormal;
        bool surface = preview;

        if (!preview
            && camera
            && Surface(new Ray(camera.transform.position, camera.transform.forward), 100f, out var hit))
        {
            point = hit.point;
            normal = hit.normal;
            surface = true;
        }

        if (!ready || !ShowGrid || Grid <= 0f || !camera || !surface)
        {
            if (_gridRoot)
            {
                _gridRoot.SetActive(false);
            }

            return;
        }

        if (!_gridRoot)
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default");
            if (!shader)
            {
                return;
            }

            _gridRoot = new GameObject("NullFrameBuildingGrid");
            _gridRoot.layer = 2;
            _gridMaterial = new Material(shader);

            if (_gridMaterial.HasProperty("_Color"))
            {
                _gridMaterial.color = Color.white;
            }

            _gridMaterial.SetInt("_SrcBlend", 5);
            _gridMaterial.SetInt("_DstBlend", 10);
            _gridMaterial.SetInt("_Cull", 0);
            _gridMaterial.SetInt("_ZWrite", 0);
            _gridMaterial.renderQueue = 3000;
            _gridMesh = new Mesh();
            _gridRoot.AddComponent<MeshFilter>().sharedMesh = _gridMesh;
            MeshRenderer renderer = _gridRoot.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _gridMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _gridStep = -1f;
        }

        if (_gridStep != Grid)
        {
            _gridStep = Grid;
            List<Vector3> vertices = new();
            List<int> triangles = new();
            List<Color> colors = new();
            float width = Mathf.Clamp(Grid * 0.018f, 0.008f, 0.08f);

            void Strip(Vector3 from, Vector3 to, Vector3 side, Color tint)
            {
                int first = vertices.Count;
                vertices.Add(from - side * width * 0.5f);
                vertices.Add(from + side * width * 0.5f);
                vertices.Add(to + side * width * 0.5f);
                vertices.Add(to - side * width * 0.5f);
                triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                colors.AddRange(Enumerable.Repeat(tint, 4));
            }

            for (int index = -16; index <= 16; index++)
            {
                Color tint = index % 4 == 0 ? new Color(0.3f, 0.9f, 1f, 0.9f) : new Color(0.15f, 0.75f, 1f, 0.7f);
                Strip(
                    new Vector3(index * Grid, 0f, -16f * Grid),
                    new Vector3(index * Grid, 0f, 16f * Grid),
                    Vector3.right,
                    tint);
                Strip(
                    new Vector3(-16f * Grid, 0f, index * Grid),
                    new Vector3(16f * Grid, 0f, index * Grid),
                    Vector3.forward,
                    tint);
            }

            _gridMesh.Clear();
            _gridMesh.vertices = vertices.ToArray();
            _gridMesh.colors = colors.ToArray();
            _gridMesh.triangles = triangles.ToArray();
            _gridMesh.RecalculateBounds();
        }

        var axes = GridPlacement.Axes(SandboxWorld.Point(normal));
        Vector3 center = SandboxWorld.Vector(GridPlacement.Anchor(
            SandboxWorld.Point(point),
            SandboxWorld.Point(normal),
            Grid));
        center += normal * 0.008f;
        _gridRoot.transform.SetPositionAndRotation(
            center,
            Quaternion.LookRotation(SandboxWorld.Vector(axes.Across), SandboxWorld.Vector(axes.Normal)));
        _gridRoot.SetActive(true);
    }

    private void ClearGrid()
    {
        if (_gridRoot)
        {
            Object.Destroy(_gridRoot);
        }

        if (_gridMesh)
        {
            Object.Destroy(_gridMesh);
        }

        if (_gridMaterial)
        {
            Object.Destroy(_gridMaterial);
        }

        _gridRoot = null;
        _gridMesh = null;
        _gridMaterial = null;
    }
}
