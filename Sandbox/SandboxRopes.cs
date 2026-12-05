using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using NullServers.Network;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed class SandboxRopes
{
    private sealed class Rope : IDisposable
    {
        internal RopeState State;
        internal GameObject Root;
        internal Mesh Mesh;
        internal SpringJoint Joint;
        internal Rigidbody Body;
        internal readonly Il2CppStructArray<Vector3> Vertices = new((Segments + 1) * Sides);
        internal Vector3 First = Vector3.positiveInfinity;
        internal Vector3 Second;
        internal bool Reversed;

        public void Dispose()
        {
            if (Joint)
            {
                Object.DestroyImmediate(Joint);
            }

            if (Root)
            {
                Object.Destroy(Root);
            }

            if (Mesh)
            {
                Object.Destroy(Mesh);
            }
        }
    }

    private const int Segments = 20;
    private const int Sides = 6;
    private static readonly float[] RingX = [1f, 0.5f, -0.5f, -1f, -0.5f, 0.5f];
    private static readonly float[] RingY = [0f, 0.8660254f, 0.8660254f, 0f, -0.8660254f, -0.8660254f];
    private readonly SandboxWorld _world;
    private readonly Dictionary<int, Rope> _ropes = new();
    private Material _material;
    private int _nextId = 1;

    internal IEnumerable<RopeState> States => _ropes.Values.Select(rope => rope.State);

    internal SandboxRopes(SandboxWorld world) => _world = world;

    internal string Create(int sender, PropToolRequest request)
    {
        if (!_world.ConsoleEnabled && !_world.Administrator(sender))
        {
            return "The sandbox console is disabled.";
        }

        if (_ropes.Count >= RopeState.Limit
            || _ropes.Values.Count(rope => rope.State.Owner == sender) >= RopeState.PlayerLimit)
        {
            return "The rope limit has been reached (64 per player, 512 per room).";
        }

        BuildingObject first = _world.Building.State(request.First);
        BuildingObject second = _world.Building.State(request.Second);
        bool admin = _world.Administrator(sender);

        if (first == null || !SandboxMessage.CanEdit(first.Owner, sender, admin) ||
            (string.IsNullOrEmpty(request.MapPath)
                && (second == null || !SandboxMessage.CanEdit(second.Owner, sender, admin))))
        {
            return "Select two editable props.";
        }

        RopeState state = new(
            _nextId,
            sender,
            request.First,
            request.Second,
            request.FirstAnchor,
            request.SecondAnchor,
            request.Length,
            request.Width,
            request.Color,
            request.MapPath);
        if (!state.Valid)
        {
            return "Ropes need a prop and another prop or map surface, a length of 0.25–60 m and a width of 0.01–0.2 m.";
        }

        GameObject a = _world.Building.Root(state.First);
        Transform target = Target(state);
        if (!a || !target)
        {
            return "The prop and target surface must be loaded before connecting a rope.";
        }

        Vector3 start = a.transform.TransformPoint(SandboxWorld.Vector(state.FirstAnchor));
        Vector3 end = target.TransformPoint(SandboxWorld.Vector(state.SecondAnchor));
        Bounds firstBounds = SandboxAssets.BoundsOf(a);
        firstBounds.Expand(0.4f);

        bool surface = state.ToMap
            ? _world.Geometry.RopeSurface(state.MapPath, state.SecondAnchor, request.MapNormal)
            : Inside(target.gameObject, end);
        if (!firstBounds.Contains(start) || !surface || Vector3.Distance(start, end) > 60f)
        {
            return "Rope anchors must be on the selected props and within 60 metres.";
        }

        if (_ropes.Values.Any(rope => state.ToMap
            ? rope.State.First == state.First
                && rope.State.MapPath == state.MapPath
                && rope.State.SecondAnchor == state.SecondAnchor
            : !rope.State.ToMap
                && (rope.State.First == state.First && rope.State.Second == state.Second
                    || rope.State.First == state.Second && rope.State.Second == state.First)))
        {
            return "These endpoints already have a rope.";
        }

        _nextId++;
        Apply(state);
        _world.Send(_world.Message(SandboxKind.Rope) with
        {
            Rope = state
        });
        return null;
    }

    private Transform Target(RopeState state)
    {
        if (state.ToMap)
        {
            return _world.Geometry.RopeTransform(state.MapPath);
        }

        GameObject root = _world.Building.Root(state.Second);
        return root ? root.transform : null;
    }

    private static bool Inside(GameObject root, Vector3 point)
    {
        Bounds bounds = SandboxAssets.BoundsOf(root);
        bounds.Expand(0.4f);
        return bounds.Contains(point);
    }

    internal string Unrope(int sender, int prop)
    {
        BuildingObject state = _world.Building.State(prop);
        bool admin = _world.Administrator(sender);
        if (state == null || !SandboxMessage.CanEdit(state.Owner, sender, admin))
        {
            return "Select an editable prop.";
        }

        int[] ids = _ropes.Where(pair => (pair.Value.State.First == prop || pair.Value.State.Second == prop) &&
            SandboxMessage.CanEdit(pair.Value.State.Owner, sender, admin)).Select(pair => pair.Key).ToArray();
        if (ids.Length == 0)
        {
            return "This prop has no removable ropes.";
        }

        foreach (int id in ids)
        {
            Remove(id);
            _world.Send(_world.Message(SandboxKind.RemoveRope) with
            {
                Id = id
            });
        }

        return null;
    }

    internal void Apply(RopeState state)
    {
        if (state?.Valid != true || state.Id == 0 || _ropes.Count >= RopeState.Limit && !_ropes.ContainsKey(state.Id))
        {
            return;
        }

        Remove(state.Id);
        _ropes[state.Id] = new Rope { State = state };
    }

    internal void Remove(int id)
    {
        if (_ropes.Remove(id, out var rope))
        {
            rope.Dispose();
        }
    }

    internal void RemoveForProp(int id)
    {
        foreach (int rope in _ropes.Where(pair => pair.Value.State.First == id
            || pair.Value.State.Second == id).Select(pair => pair.Key).ToArray())
        {
            Remove(rope);
        }
    }

    internal void Snapshot(Il2CppFishNet.Connection.NetworkConnection connection)
    {
        foreach (Rope rope in _ropes.Values)
        {
            _world.Queue(_world.Message(SandboxKind.Rope) with
            {
                Rope = rope.State
            }, connection);
        }
    }

    internal void Update()
    {
        foreach (Rope rope in _ropes.Values)
        {
            GameObject first = _world.Building.Root(rope.State.First);
            Transform second = Target(rope.State);
            if (!first || !second)
            {
                continue;
            }

            if (!rope.Root)
            {
                CreateVisual(rope);
            }

            UpdateJoint(rope, first, second);
            Vector3 a = first.transform.TransformPoint(SandboxWorld.Vector(rope.State.FirstAnchor));
            Vector3 b = second.TransformPoint(SandboxWorld.Vector(rope.State.SecondAnchor));
            if ((rope.First - a).sqrMagnitude < 0.000001f && (rope.Second - b).sqrMagnitude < 0.000001f)
            {
                continue;
            }

            rope.First = a;
            rope.Second = b;
            Draw(rope, a, b);
        }
    }

    private void CreateVisual(Rope rope)
    {
        if (!_material)
        {
            _material = new Material(Shader.Find("Unlit/Color"));
        }

        rope.Root = new GameObject("NullFrameRope-" + rope.State.Id);
        rope.Mesh = new Mesh { name = "NullFrameRopeMesh" };
        int[] triangles = new int[Segments * Sides * 6];

        for (int segment = 0; segment < Segments; segment++)
        {
            for (int side = 0; side < Sides; side++)
            {
                int offset = (segment * Sides + side) * 6;
                int a = segment * Sides + side;
                int b = segment * Sides + (side + 1) % Sides;
                int c = a + Sides;
                int d = b + Sides;
                triangles[offset] = a;
                triangles[offset + 1] = b;
                triangles[offset + 2] = c;
                triangles[offset + 3] = b;
                triangles[offset + 4] = d;
                triangles[offset + 5] = c;
            }
        }

        rope.Mesh.vertices = rope.Vertices;
        rope.Mesh.triangles = new Il2CppStructArray<int>(triangles);
        rope.Root.AddComponent(Il2CppType.Of<MeshFilter>()).Cast<MeshFilter>().sharedMesh = rope.Mesh;
        MeshRenderer renderer = rope.Root.AddComponent(Il2CppType.Of<MeshRenderer>()).Cast<MeshRenderer>();
        renderer.sharedMaterial = _material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        ColorUtility.TryParseHtmlString(rope.State.Color, out Color color);
        MaterialPropertyBlock block = new();
        block.SetColor("_Color", color);
        renderer.SetPropertyBlock(block);
    }

    private static void Draw(Rope rope, Vector3 a, Vector3 b)
    {
        Vector3 direction = b - a;
        float distance = direction.magnitude;
        float sag = Mathf.Sqrt(Mathf.Max(0f, rope.State.Length * rope.State.Length - distance * distance)) * 0.4f;

        for (int segment = 0; segment <= Segments; segment++)
        {
            float t = segment / (float)Segments;
            Vector3 center = Vector3.Lerp(a, b, t) + Vector3.down * (4f * sag * t * (1f - t));
            Vector3 tangent = direction + Vector3.down * (4f * sag * (1f - 2f * t));

            if (tangent.sqrMagnitude < 0.000001f)
            {
                tangent = Vector3.forward;
            }

            tangent.Normalize();
            Vector3 side = Vector3.Cross(tangent, Mathf.Abs(tangent.y) > 0.95f
                ? Vector3.forward
                : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(tangent, side);

            for (int ring = 0; ring < Sides; ring++)
            {
                rope.Vertices[segment * Sides + ring] = center + (side * RingX[ring] + up * RingY[ring]) * (rope.State.Width * 0.5f);
            }
        }

        rope.Mesh.vertices = rope.Vertices;
        rope.Mesh.RecalculateBounds();
    }

    private void UpdateJoint(Rope rope, GameObject first, Transform second)
    {
        if (!_world.IsHost)
        {
            return;
        }

        Rigidbody a = first.GetComponent<Rigidbody>();
        Rigidbody b = second.GetComponent<Rigidbody>();
        bool reversed = (!a || a.isKinematic) && b && !b.isKinematic;
        Rigidbody body = reversed ? b : a;
        Rigidbody other = reversed ? a : b;

        if (!body || body.isKinematic)
        {
            if (rope.Joint)
            {
                Object.DestroyImmediate(rope.Joint);
            }

            rope.Joint = null;
            rope.Body = null;
            return;
        }

        if (!rope.Joint || rope.Body != body || rope.Reversed != reversed)
        {
            if (rope.Joint)
            {
                Object.DestroyImmediate(rope.Joint);
            }

            rope.Body = body;
            rope.Reversed = reversed;
            rope.Joint = body.gameObject.AddComponent(Il2CppType.Of<SpringJoint>()).Cast<SpringJoint>();
        }

        Vector3 local = SandboxWorld.Vector(reversed ? rope.State.SecondAnchor : rope.State.FirstAnchor);
        Vector3 connected = SandboxWorld.Vector(reversed ? rope.State.FirstAnchor : rope.State.SecondAnchor);
        Transform target = reversed ? first.transform : second;
        SpringJoint joint = rope.Joint;
        joint.autoConfigureConnectedAnchor = false;
        joint.connectedBody = other;
        joint.anchor = local;
        joint.connectedAnchor = other ? connected : target.TransformPoint(connected);
        joint.minDistance = 0f;
        joint.maxDistance = rope.State.Length;
        float mass = other && !other.isKinematic ? body.mass * other.mass / (body.mass + other.mass) : body.mass;
        joint.spring = mass * 600f;
        joint.damper = mass * 40f;
        joint.tolerance = 0.01f;
        joint.enableCollision = true;
    }

    internal void Clear()
    {
        foreach (Rope rope in _ropes.Values)
        {
            rope.Dispose();
        }

        _ropes.Clear();
        _nextId = 1;
        if (_material)
        {
            Object.Destroy(_material);
        }

        _material = null;
    }
}
