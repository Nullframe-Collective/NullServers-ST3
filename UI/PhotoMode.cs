using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering;

namespace NullServers.UI;

internal sealed class PhotoMode : IDisposable
{
    private readonly Sandbox.SandboxWorld _world;
    private readonly Dictionary<IntPtr, (Canvas Canvas, bool Enabled)> _canvases = new();
    private Camera _original;
    private Camera _camera;
    private FPScontroller _body;
    private Transform _model;
    private bool _modelActive;
    private readonly Dictionary<IntPtr, (Renderer Renderer, bool ForceOff, ShadowCastingMode Shadows)> _renderers = new();
    private readonly Dictionary<IntPtr, (Renderer Renderer, bool ForceOff)> _viewModel = new();
    private readonly Dictionary<IntPtr, (Camera Camera, bool Enabled)> _viewCameras = new();
    private float _canvasAt;
    private float _modelAt;
    private float _viewAt;
    private bool _cameraEnabled;
    private string _tag;
    private Vector2 _angles;

    internal static bool Hidden { get; private set; }
    internal static bool KeepNames { get; set; } = true;
    internal static bool OwnName { get; private set; }
    internal bool Flying => _camera;

    internal PhotoMode(Sandbox.SandboxWorld world)
    {
        _world = world;
    }

    internal void Update()
    {
        bool room = RoomMultiplayerMenu.Current is { } menu && menu.IsInitialized;
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        if (room && locked && !Sandbox.SandboxWorld.Typing() && Input.GetKeyDown(KeyCode.F8))
        {
            Hidden = !Hidden;
        }

        if (!room || !locked || Input.GetKeyDown(KeyCode.Escape))
        {
            Hidden = false;
        }

        if (Hidden)
        {
            if (Time.unscaledTime >= _canvasAt)
            {
                _canvasAt = Time.unscaledTime + 0.2f;
                foreach (Canvas canvas in UnityEngine.Object.FindObjectsOfType<Canvas>(true))
                {
                    if (!_canvases.ContainsKey(canvas.Pointer))
                    {
                        _canvases[canvas.Pointer] = (canvas, canvas.enabled);
                    }
                }
            }

            foreach (var item in _canvases.Values)
            {
                if (item.Canvas && item.Canvas.enabled)
                {
                    item.Canvas.enabled = false;
                }
            }
        }
        else
        {
            RestoreUi();
        }

        bool ghost = _world.Active && _world.Effects(_world.LocalId).Ghost && _world.LocalMovement;
        OwnName = ghost;

        if (!ghost)
        {
            StopCamera();
            return;
        }

        if (_camera && _body != _world.LocalMovement)
        {
            StopCamera();
        }

        if (!_camera)
        {
            _body = _world.LocalMovement;
            _original = Camera.main;
            if (!_original)
            {
                return;
            }

            _tag = _original.tag;
            _cameraEnabled = _original.enabled;
            GameObject root = new("NullFramePhotoCamera");
            _camera = root.AddComponent<Camera>();
            _camera.CopyFrom(_original);
            _camera.targetTexture = null;
            _camera.cullingMask = ~((1 << 9) | (1 << 5));
            _camera.depth = 100f;
            _camera.clearFlags = CameraClearFlags.Skybox;
            _camera.transform.SetPositionAndRotation(
                _original.transform.position - _original.transform.forward * 3f + Vector3.up * 0.5f,
                _original.transform.rotation);
            _angles = new(_original.transform.eulerAngles.y, Mathf.DeltaAngle(0f, _original.transform.eulerAngles.x));
            _original.tag = "Untagged";
            _original.enabled = false;
            root.tag = "MainCamera";
        }

        if (_original)
        {
            _original.enabled = false;
        }

        RevealModel();
        HideViewModel();
        if (Cursor.lockState != CursorLockMode.Locked || Sandbox.SandboxWorld.Typing())
        {
            return;
        }

        _angles.x += Input.GetAxis("Mouse X") * 2f;
        _angles.y = Mathf.Clamp(_angles.y - Input.GetAxis("Mouse Y") * 2f, -89f, 89f);
        _camera.transform.rotation = Quaternion.Euler(_angles.y, _angles.x, 0f);
        Vector3 direction = new((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
            (Input.GetKey(KeyCode.Space) ? 1 : 0) - (Input.GetKey(KeyCode.LeftControl) ? 1 : 0),
            (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
        _camera.transform.position += _camera.transform.TransformDirection(direction.normalized) *
            _world.Environment.FlightSpeed * (Input.GetKey(KeyCode.LeftShift)
                ? 2.5f
                : 1f) * Mathf.Min(Time.unscaledDeltaTime, 0.05f);
    }

    private void RevealModel()
    {
        if (!_world.Effects(_world.LocalId).Visible)
        {
            return;
        }

        if (!_model)
        {
            _model = Sandbox.SandboxWorld.Avatar(_world.LocalId)?.Model;
            if (!_model)
            {
                return;
            }

            _modelActive = _model.gameObject.activeSelf;
        }

        _model.gameObject.SetActive(true);
        if (Time.unscaledTime >= _modelAt)
        {
            _modelAt = Time.unscaledTime + 0.25f;
            foreach (Renderer renderer in _model.GetComponentsInChildren<Renderer>(true))
            {
                if (!_renderers.ContainsKey(renderer.Pointer))
                {
                    _renderers[renderer.Pointer] = (renderer, renderer.forceRenderingOff, renderer.shadowCastingMode);
                }
            }
        }

        foreach (var state in _renderers.Values)
        {
            if (!state.Renderer)
            {
                continue;
            }

            state.Renderer.forceRenderingOff = false;
            if (state.Renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
            {
                state.Renderer.shadowCastingMode = ShadowCastingMode.On;
            }
        }
    }

    private void HideViewModel()
    {
        if (!_original)
        {
            return;
        }

        if (Time.unscaledTime >= _viewAt)
        {
            _viewAt = Time.unscaledTime + 0.25f;

            foreach (Camera camera in _original.GetComponentsInChildren<Camera>(true))
            {
                if (camera != _original && !_viewCameras.ContainsKey(camera.Pointer))
                {
                    _viewCameras[camera.Pointer] = (camera, camera.enabled);
                }
            }

            foreach (Renderer renderer in _original.GetComponentsInChildren<Renderer>(true))
            {
                if (!_viewModel.ContainsKey(renderer.Pointer) && !(_model && renderer.transform.IsChildOf(_model)))
                {
                    _viewModel[renderer.Pointer] = (renderer, renderer.forceRenderingOff);
                }
            }
        }

        foreach (var state in _viewCameras.Values)
        {
            if (state.Camera && state.Camera.enabled)
            {
                state.Camera.enabled = false;
            }
        }

        foreach (var state in _viewModel.Values)
        {
            if (state.Renderer)
            {
                state.Renderer.forceRenderingOff = true;
            }
        }
    }

    private void RestoreViewModel()
    {
        foreach (var state in _viewCameras.Values)
        {
            if (state.Camera)
            {
                state.Camera.enabled = state.Enabled;
            }
        }

        foreach (var state in _viewModel.Values)
        {
            if (state.Renderer)
            {
                state.Renderer.forceRenderingOff = state.ForceOff;
            }
        }

        _viewCameras.Clear();
        _viewModel.Clear();
        _viewAt = 0f;
    }

    private void RestoreUi()
    {
        foreach (var item in _canvases.Values)
        {
            if (item.Canvas)
            {
                item.Canvas.enabled = item.Enabled;
            }
        }

        _canvases.Clear();
        _canvasAt = 0f;
    }

    private void StopCamera()
    {
        RestoreViewModel();

        foreach (var state in _renderers.Values)
        {
            if (!state.Renderer)
            {
                continue;
            }

            state.Renderer.forceRenderingOff = state.ForceOff;
            state.Renderer.shadowCastingMode = state.Shadows;
        }

        _renderers.Clear();
        if (_model)
        {
            _model.gameObject.SetActive(_modelActive);
        }

        _model = null;
        _body = null;
        if (!_camera)
        {
            return;
        }

        if (_original)
        {
            _original.tag = _tag;
            _original.enabled = _cameraEnabled;
        }

        UnityEngine.Object.Destroy(_camera.gameObject);
        _camera = _original = null;
    }

    public void Dispose()
    {
        Hidden = OwnName = false;
        RestoreUi();
        StopCamera();
    }
}

[HarmonyPatch]
internal static class PhotoGuiPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => typeof(RoomMultiplayerMenu).Assembly.GetTypes()
        .Where(type => typeof(MonoBehaviour).IsAssignableFrom(type))
        .Concat(MelonBase.RegisteredMelons.Select(melon => melon.GetType())).Distinct()
        .Select(type => type.GetMethod(
            "OnGUI",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        .Where(method => method != null && method.GetParameters().Length == 0);

    private static bool Prefix(MethodBase __originalMethod) => !PhotoMode.Hidden
        || __originalMethod.DeclaringType == typeof(RagdollController)
        || PhotoMode.KeepNames && __originalMethod.DeclaringType == typeof(Core);
}
