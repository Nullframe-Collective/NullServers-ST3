using System.Text.Json;
using Il2CppInterop.Runtime;
using NullServers.Network;
using UnityEngine;

namespace NullServers.Sandbox;

internal enum HandTool
{
    Select,
    Duplicate,
    Weld,
    Unweld,
    Freeze,
    Unfreeze,
    Hide,
    Show,
    Collision,
    NoCollision,
    Effects,
    NoEffects,
    Fullbright,
    RGB,
    ClearEffect,
    Rope,
    Unrope,
    RemoveRagdoll
}

internal sealed record PropToolRequest(HandTool Tool, int First, int Second = 0, Point3 FirstAnchor = null, Point3 SecondAnchor = null,
    float Length = 0f, float Width = 0.025f, string Color = "#B59D72", string MapPath = null, Point3 MapNormal = null);

internal sealed partial class SandboxBuilding
{
    internal float Grid { get; set; }

    private HandTool _tool;

    internal HandTool Tool
    {
        get => _tool;
        set
        {
            _tool = value;
            _weldFirst = 0;
            _ropeFirst = null;
        }
    }

    private int _weldFirst;

    private sealed record RopeEndpoint(int Prop, string Path, Point3 Local, Point3 Normal);

    private RopeEndpoint _ropeFirst;

    internal float RopeLength { get; set; }
    internal float RopeWidth { get; set; } = 0.025f;
    internal string RopeColor { get; set; } = "#B59D72";

    private float Snap(float value) => Mathf.Round(value / Grid) * Grid;

    private bool UseTool()
    {
        if (Tool == HandTool.Select)
        {
            return false;
        }

        if (Tool == HandTool.RemoveRagdoll)
        {
            _world.Ragdolls.DeleteAimed();
            return true;
        }

        if (Tool == HandTool.Rope)
        {
            return UseRope();
        }

        Placed target = Target();
        if (target == null)
        {
            return true;
        }

        if (Tool == HandTool.Duplicate)
        {
            BuildingObject state = target.State;
            Stop();
            _draft = state with
            {
                Id = 0,
                Owner = _world.LocalId,
                Revision = 0,
                Weld = 0
            };
            CreateGhost();
            ToolSounds.Play(HandTool.Select);
            return true;
        }

        int first = target.State.Id;
        if (Tool == HandTool.Weld && _weldFirst == 0)
        {
            _weldFirst = first;
            _world.SetStatus("Select the second prop to weld. Both props must be editable.");
            ToolSounds.Play(HandTool.Select);
            return true;
        }

        PropToolRequest request = new(Tool, Tool == HandTool.Weld
            ? _weldFirst
            : first, Tool == HandTool.Weld ? first : 0);
        _weldFirst = 0;
        _world.Submit(_world.Message(SandboxKind.Tool) with
        {
            Data = JsonSerializer.Serialize(request)
        });
        return true;
    }

    private bool UseRope()
    {
        Camera camera = Camera.main;
        if (!camera || !Surface(new Ray(camera.transform.position, camera.transform.forward), 40f, out RaycastHit hit))
        {
            return true;
        }

        Placed prop = PlacedAt(hit.transform);
        string path = prop == null ? _world.Geometry.RopePath(hit.collider) : null;
        Transform root = prop?.Root?.transform ?? _world.Geometry.RopeTransform(path);
        if (!root)
        {
            _world.SetStatus("Select a prop or a solid map surface.");
            return true;
        }

        RopeEndpoint endpoint = new(prop?.State.Id
            ?? 0, path, SandboxWorld.Point(root.InverseTransformPoint(hit.point)),
            path == null ? null : SandboxWorld.Point(root.InverseTransformDirection(hit.normal).normalized));
        if (_ropeFirst == null)
        {
            _ropeFirst = endpoint;
            _world.SetStatus("Select the other endpoint. At least one endpoint must be a prop.");
            ToolSounds.Play(HandTool.Select);
            return true;
        }

        RopeEndpoint first = _ropeFirst.Prop > 0 ? _ropeFirst : endpoint;
        RopeEndpoint second = _ropeFirst.Prop > 0 ? endpoint : _ropeFirst;
        if (first.Prop == 0)
        {
            _world.SetStatus("At least one endpoint must be a prop.");
            return true;
        }

        Transform a = Root(first.Prop)?.transform;
        Transform b = second.Prop > 0 ? Root(second.Prop)?.transform : _world.Geometry.RopeTransform(second.Path);
        _ropeFirst = null;
        if (!a || !b)
        {
            return true;
        }

        float length = RopeLength > 0f
            ? RopeLength
            : Mathf.Clamp(
                Vector3.Distance(
                    a.TransformPoint(SandboxWorld.Vector(first.Local)),
                    b.TransformPoint(SandboxWorld.Vector(second.Local))),
                RopeState.MinLength,
                RopeState.MaxLength);
        PropToolRequest request = new(
            Tool,
            first.Prop,
            second.Prop,
            first.Local,
            second.Local,
            length,
            RopeWidth,
            RopeColor,
            second.Path,
            second.Normal);
        _world.Submit(_world.Message(SandboxKind.Tool) with
        {
            Data = JsonSerializer.Serialize(request)
        });
        return true;
    }

    internal string ToolRequest(int sender, string json)
    {
        if (!_world.ConsoleEnabled && !_world.Administrator(sender))
        {
            return "The sandbox console is disabled.";
        }

        PropToolRequest request = JsonPacket.Read<PropToolRequest>(json, 512);
        if (request == null || !Enum.IsDefined(typeof(HandTool), request.Tool) ||
            !_objects.TryGetValue(request.First, out var first))
        {
            return "Select an existing prop.";
        }

        if (!SandboxMessage.CanEdit(first.State.Owner, sender, _world.Administrator(sender)))
        {
            return "This prop belongs to another player.";
        }

        if (request.Tool == HandTool.Rope)
        {
            return CompleteTool(sender, request.Tool, _world.Ropes.Create(sender, request));
        }

        if (request.Tool == HandTool.Unrope)
        {
            return CompleteTool(sender, request.Tool, _world.Ropes.Unrope(sender, request.First));
        }

        BuildingObject state = first.State;
        switch (request.Tool)
        {
            case HandTool.Weld:
                if (request.First == request.Second || !_objects.TryGetValue(request.Second, out var second) ||
                    !SandboxMessage.CanEdit(second.State.Owner, sender, _world.Administrator(sender)))
                {
                    return "Select two editable props.";
                }

                if (Vector3.Distance(first.Root.transform.position, second.Root.transform.position) > 30f)
                {
                    return "Props must be within 30 metres.";
                }

                int parent = request.Second;

                for (int count = 0; parent != 0 && count <= _objects.Count; count++)
                {
                    if (parent == request.First)
                    {
                        return "A weld cannot form a cycle.";
                    }

                    parent = State(parent)?.Weld ?? 0;
                }

                state = state with
                {
                    Weld = request.Second,
                    Dynamic = true
                };
                break;
            case HandTool.Unweld:
                state = state with
                {
                    Weld = 0
                };
                break;
            case HandTool.Freeze:
                state = state with
                {
                    Dynamic = false,
                    Weld = 0
                };
                break;
            case HandTool.Unfreeze:
                state = state with
                {
                    Dynamic = true
                };
                break;
            case HandTool.Hide:
                state = state with
                {
                    Hidden = true
                };
                break;
            case HandTool.Show:
                state = state with
                {
                    Hidden = false
                };
                break;
            case HandTool.Collision:
                state = state with
                {
                    Solid = true
                };
                break;
            case HandTool.NoCollision:
                state = state with
                {
                    Solid = false
                };
                break;
            case HandTool.Effects:
                state = state with
                {
                    Effects = true
                };
                break;
            case HandTool.NoEffects:
                state = state with
                {
                    Effects = false
                };
                break;
            case HandTool.Fullbright:
                state = state with
                {
                    Decoration = 1,
                    Effects = true
                };
                break;
            case HandTool.RGB:
                state = state with
                {
                    Decoration = 2,
                    Effects = true
                };
                break;
            case HandTool.ClearEffect:
                state = state with
                {
                    Decoration = 0
                };
                break;
            default:
                return "Unknown prop tool.";
        }

        return CompleteTool(sender, request.Tool, Place(sender, _world.Message(SandboxKind.Edit) with
        {
            Object = state
        }, _world.Administrator(sender)));
    }

    private string CompleteTool(int sender, HandTool tool, string error)
    {
        if (error != null)
        {
            return error;
        }

        if (sender == _world.LocalId)
        {
            ToolSounds.Play(tool);
        }

        _world.Send(_world.Message(SandboxKind.ToolFeedback) with
        {
            Id = sender,
            Sequence = (int)tool
        });
        return null;
    }

    private string ValidateWeld(
        int sender,
        BuildingObject state,
        bool admin,
        IReadOnlyDictionary<int, BuildingObject> changes = null)
    {
        if (state.Weld == 0)
        {
            return null;
        }

        if (!state.Dynamic)
        {
            return "Welded objects must have physics enabled.";
        }

        BuildingObject Find(int id) => changes?.GetValueOrDefault(id) ?? State(id);

        BuildingObject target = Find(state.Weld);
        if (target == null || !SandboxMessage.CanEdit(target.Owner, sender, admin))
        {
            return "Weld target is missing or belongs to another player.";
        }

        if (Vector3.Distance(SandboxWorld.Vector(state.Position), SandboxWorld.Vector(target.Position)) > 30f)
        {
            return "Welded props must be within 30 metres.";
        }

        HashSet<int> visited = new() { state.Id };
        int id = state.Weld;

        while (id != 0)
        {
            if (!visited.Add(id) || visited.Count > 64)
            {
                return "A weld cannot form a cycle or contain more than 64 props.";
            }

            id = Find(id)?.Weld ?? 0;
        }

        return null;
    }

    private static void Decorate(Placed item)
    {
        if (item.State.Decoration == 0 || !item.State.Effects)
        {
            return;
        }

        var sample = Room.ColorAnimation.Sample(1, item.State.Color, "#FFFFFF", 0.1f, RoomMusic.Clock);
        foreach (var pair in item.Materials)
        {
            if (item.State.Decoration == 1)
            {
                Shader shader = Shader.Find(item.State.Opacity < 1f ? "Unlit/Transparent" : "Unlit/Texture");
                if (shader)
                {
                    pair.Material.shader = shader;
                }
            }
            else
            {
                pair.Material.color = new Color(sample.R, sample.G, sample.B, item.State.Opacity);
            }
        }
    }

    private void UpdateWelds()
    {
        foreach (Placed item in _objects.Values)
        {
            GameObject target = item.State.Weld > 0 ? Root(item.State.Weld) : null;
            Rigidbody other = target ? target.GetComponent<Rigidbody>() : null;

            if (_world.IsHost && target && !other)
            {
                other = target.AddComponent(Il2CppType.Of<Rigidbody>()).Cast<Rigidbody>();
                other.isKinematic = true;
                other.useGravity = false;
            }

            bool active = _world.IsHost && item.State.Dynamic && other;
            if (!active)
            {
                if (item.Weld)
                {
                    UnityEngine.Object.DestroyImmediate(item.Weld);
                }

                item.Weld = null;
                continue;
            }

            if (!item.Weld)
            {
                item.Weld = item.Root.AddComponent(Il2CppType.Of<FixedJoint>()).Cast<FixedJoint>();
            }

            if (item.Weld.connectedBody != other)
            {
                item.Weld.autoConfigureConnectedAnchor = true;
                item.Weld.connectedBody = other;
                item.Weld.enableCollision = false;
            }
        }
    }
}
