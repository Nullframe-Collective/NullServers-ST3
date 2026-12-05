using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NullServers.Customization;

internal sealed class MenuCharacterRotation
{
    private CharacterCustomization _source;
    private Light _previewLight;
    private AmbientMode _ambientMode;
    private Color _ambientColor;
    private Scene _lightingScene;
    private Transform _model;
    private Transform _originalModel;
    private Quaternion _base;
    private Quaternion _originalBase;
    private bool _open;
    private bool _dragging;
    private float _mouseX;
    private float _yaw;
    private readonly Il2CppSystem.Collections.Generic.List<RaycastResult> _hits = new();

    internal bool Visible => _open;

    internal void Update()
    {
        if (SceneManager.GetActiveScene().name != "MainMenu")
        {
            Reset();
            _source = null;
            return;
        }

        if (!_source)
        {
            _source = Object.FindObjectOfType<CharacterCustomization>();
        }

        if (!_source || !_source.PreviewOpen)
        {
            Reset();
            return;
        }

        if (!_open)
        {
            _model = _source.PreviewModel;
            _originalModel = _source.OriginalPreviewModel;
            _base = _model ? _model.localRotation : Quaternion.identity;
            _originalBase = _originalModel ? _originalModel.localRotation : Quaternion.identity;
            _ambientMode = RenderSettings.ambientMode;
            _ambientColor = RenderSettings.ambientLight;
            _lightingScene = SceneManager.GetActiveScene();
            _open = true;
        }

        UpdateLight();

        Drag(Input.mousePosition, Input.GetMouseButtonDown(0), Input.GetMouseButton(0) && Application.isFocused);
    }

    private void UpdateLight()
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white * 0.28f;
        Camera camera = Camera.main;
        if (!camera)
        {
            return;
        }

        if (!_previewLight)
        {
            GameObject root = new("NullframeCharacterPreviewLight");
            root.transform.SetParent(camera.transform, false);
            root.transform.localRotation = Quaternion.identity;
            _previewLight = root.AddComponent<Light>();
            _previewLight.type = LightType.Directional;
            _previewLight.color = Color.white;
            _previewLight.intensity = 0.65f;
            _previewLight.shadows = LightShadows.None;
            _previewLight.renderMode = LightRenderMode.ForcePixel;
            Transform model = _model && _model.gameObject.activeInHierarchy ? _model : _originalModel;
            int mask = 0;
            if (model)
            {
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    mask |= 1 << renderer.gameObject.layer;
                }
            }

            int ui = LayerMask.NameToLayer("UI");
            _previewLight.cullingMask = ui >= 0 ? mask | (1 << ui) : mask;
        }
    }

    private void Drag(Vector3 pointer, bool pressed, bool held)
    {
        if (pressed)
        {
            _dragging = CanDrag(pointer);
            _mouseX = pointer.x;
        }

        if (!_dragging)
        {
            return;
        }

        if (!held)
        {
            _dragging = false;
            return;
        }

        float movement = pointer.x - _mouseX;
        _mouseX = pointer.x;
        if (movement == 0f)
        {
            return;
        }

        _yaw = Mathf.Repeat(_yaw - movement * 540f / Mathf.Max(1, Screen.width), 360f);
        Quaternion rotation = Quaternion.AngleAxis(_yaw, Vector3.up);
        if (_model)
        {
            _model.localRotation = rotation * _base;
        }

        if (_originalModel)
        {
            _originalModel.localRotation = rotation * _originalBase;
        }
    }

    private bool CanDrag(Vector3 pointer)
    {
        if (pointer.x < Screen.width * 0.48f || pointer.x > Screen.width * 0.91f ||
            pointer.y < Screen.height * 0.02f || pointer.y > Screen.height * 0.8f)
        {
            return false;
        }

        EventSystem system = EventSystem.current;
        if (!system)
        {
            return true;
        }

        PointerEventData data = new(system)
        {
            position = new Vector2(pointer.x, pointer.y)
        };
        system.RaycastAll(data, _hits);
        bool blocked = false;
        foreach (RaycastResult hit in _hits)
        {
            if (hit.gameObject && hit.gameObject.GetComponentInParent(Il2CppType.Of<Selectable>()))
            {
                blocked = true;
                break;
            }
        }

        _hits.Clear();
        return !blocked;
    }

    internal void Reset()
    {
        if (_previewLight)
        {
            Object.Destroy(_previewLight.gameObject);
        }

        _previewLight = null;
        if (!_open)
        {
            return;
        }

        if (_lightingScene == SceneManager.GetActiveScene())
        {
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientLight = _ambientColor;
        }

        if (_yaw != 0f && _model)
        {
            _model.localRotation = _base;
        }

        if (_yaw != 0f && _originalModel)
        {
            _originalModel.localRotation = _originalBase;
        }

        _open = _dragging = false;
        _yaw = 0f;
    }
}
