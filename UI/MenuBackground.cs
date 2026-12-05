using Il2Cpp;
using Il2CppInterop.Runtime;
using MelonLoader.Utils;
using NullServers.Additional;
using NullServers.Content;
using NullServers.Customization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.UI;

internal sealed class MenuBackground : IDisposable
{
    private const int MaxFileSize = 32 * 1024 * 1024;
    private readonly string _file = ContentFolders.PathFor(MelonEnvironment.UserDataDirectory, "MenuBackground");
    private GameObject _home;
    private GameObject _options;
    private Camera _camera;
    private SpriteRenderer _renderer;
    private Sprite _original;
    private Sprite _wallpaper;
    private CameraFilterPack_Colors_Adjust_PreFilters _colorFilter;
    private bool _filterEnabled;
    private bool _filterOverridden;
    private Vector3 _originalScale;
    private Vector3 _originalPosition;
    private Quaternion _originalRotation;
    private float _depth;
    private float _viewHeight;
    private float _viewWidth;
    private MenuMediaDialog _dialog;
    private Texture2D _texture;
    private GifTexture _animation;
    private Task<(byte[] Bytes, GifImage Gif)> _load;
    private bool _save;

    internal void Bind(RectTransform options, GameUi ui, Camera camera)
    {
        Dispose();
        _options = options.gameObject;
        _home = options.parent.Find("MainMenu")?.gameObject;
        _camera = camera;
        _colorFilter = camera ? camera.GetComponent<CameraFilterPack_Colors_Adjust_PreFilters>() : null;
        _filterEnabled = _colorFilter && _colorFilter.enabled;
        Transform background = camera ? camera.transform.parent?.Find("BG/Background") : null;
        _renderer = background
            ? background.GetComponent(Il2CppType.Of<SpriteRenderer>())?.TryCast<SpriteRenderer>()
            : null;
        if (_renderer)
        {
            _original = _renderer.sprite;
            _originalScale = _renderer.transform.localScale;
            _originalPosition = _renderer.transform.localPosition;
            _originalRotation = _renderer.transform.localRotation;
            _depth = Vector3.Dot(_renderer.transform.position - camera.transform.position, camera.transform.forward);
        }

        _dialog = new(
            options,
            ui,
            "Menu Background",
            "Choose a PNG, JPG or GIF from your computer.",
            "Choose Image",
            Choose,
            Reset);
        if (_renderer && File.Exists(_file))
        {
            Load(_file, false);
        }
    }

    internal void Open() => _dialog.Open();

    internal void Update()
    {
        _dialog?.Update();
        if (!_renderer || !_camera)
        {
            AbandonLoad();
            ClearTexture();
            return;
        }

        if (_load?.IsCompleted == true)
        {
            CompleteLoad();
        }
    }

    internal void LateUpdate(bool preview)
    {
        if (!_renderer || !_camera)
        {
            return;
        }

        if (_wallpaper && (_home && _home.activeInHierarchy || _options && _options.activeInHierarchy || preview))
        {
            Display();
            _animation?.Update(Time.unscaledTimeAsDouble);
        }
        else
        {
            RestoreSprite();
        }
    }

    private void Display()
    {
        if (_colorFilter)
        {
            if (!_filterOverridden)
            {
                _filterEnabled = _colorFilter.enabled;
                _filterOverridden = true;
            }

            _colorFilter.enabled = false;
        }

        Transform transform = _renderer.transform;
        float depth = Mathf.Clamp(_depth, _camera.nearClipPlane + 1f, _camera.farClipPlane * 0.95f);
        Vector3 position = _camera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, depth));
        float height = _camera.orthographic
            ? 2f * _camera.orthographicSize
            : 2f * depth * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float width = height * _camera.aspect;
        if (_renderer.sprite == _wallpaper && _viewHeight == height && _viewWidth == width &&
            transform.position == position && transform.rotation == _camera.transform.rotation)
        {
            return;
        }

        transform.position = position;
        transform.rotation = _camera.transform.rotation;
        _viewHeight = height;
        _viewWidth = width;
        Vector3 size = _wallpaper.bounds.size;
        Vector3 inherited = transform.parent.lossyScale;
        float scale = Mathf.Max(width / size.x, height / size.y) * 1.025f;
        transform.localScale = new Vector3(scale / Mathf.Abs(inherited.x), scale / Mathf.Abs(inherited.y), 1f);
        _renderer.sprite = _wallpaper;
    }

    private void RestoreSprite()
    {
        if (_filterOverridden)
        {
            if (_colorFilter)
            {
                _colorFilter.enabled = _filterEnabled;
            }

            _filterOverridden = false;
        }

        if (!_renderer || !_wallpaper || _renderer.sprite != _wallpaper)
        {
            return;
        }

        _renderer.sprite = _original;
        _renderer.transform.localScale = _originalScale;
        _renderer.transform.localPosition = _originalPosition;
        _renderer.transform.localRotation = _originalRotation;
    }

    private void Choose()
    {
        if (_load != null)
        {
            return;
        }

        if (!_renderer)
        {
            _dialog.Status("The game's menu background is unavailable.");
            return;
        }

        try
        {
            string path = LocalFilePicker.Choose("Choose a main menu background", "Images", "*.png;*.jpg;*.jpeg;*.gif");
            if (path != null)
            {
                Load(path, true);
            }
        }
        catch (IOException exception)
        {
            _dialog.Status(exception.Message);
        }
    }

    private void Load(string path, bool save)
    {
        _save = save;
        _dialog.Status("Loading image...");
        _load = Task.Run(() =>
        {
            using FileStream file = File.OpenRead(path);
            long length = file.Length;
            if (length is <= 0 or > MaxFileSize)
            {
                throw new InvalidDataException("Choose an image up to 32 MB.");
            }

            byte[] bytes = new byte[(int)length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int read = file.Read(bytes, offset, bytes.Length - offset);
                if (read == 0)
                {
                    throw new EndOfStreamException("The image changed while it was being read.");
                }

                offset += read;
            }

            if (!ImageDimensions.Allowed(bytes, 4096))
            {
                throw new InvalidDataException("Choose a PNG, JPG or GIF up to 4096 × 4096.");
            }

            GifImage gif = GifImage.IsGif(bytes) ? GifImage.Decode(bytes) : null;
            return (bytes, gif);
        });
    }

    private void CompleteLoad()
    {
        Texture2D texture = null;
        GifTexture animation = null;
        Sprite sprite = null;
        try
        {
            var (bytes, gif) = _load.GetAwaiter().GetResult();
            if (gif == null)
            {
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(texture, bytes, true))
                {
                    throw new InvalidDataException("The image could not be decoded.");
                }
            }
            else
            {
                animation = new GifTexture(gif, Time.unscaledTimeAsDouble);
                texture = animation.Texture;
            }

            sprite = Sprite.Create(texture, new Rect(
                0f,
                0f,
                texture.width,
                texture.height), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect);
            if (!sprite)
            {
                throw new InvalidDataException("The menu could not create a sprite from this image.");
            }

            if (_save)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                string temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllBytes(temporary, bytes);
                    File.Move(temporary, _file, true);
                }
                finally
                {
                    File.Delete(temporary);
                }
            }

            ClearTexture();
            _wallpaper = sprite;
            _texture = texture;
            _animation = animation;
            sprite = null;
            texture = null;
            animation = null;
            _dialog.Status("Custom background applied.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or ArgumentException or
            InvalidDataException or Il2CppException)
        {
            _dialog.Status(exception.Message);
        }
        finally
        {
            if (sprite)
            {
                Object.Destroy(sprite);
            }

            DestroyTexture(texture, animation);
            _load = null;
        }
    }

    private void Reset()
    {
        try
        {
            File.Delete(_file);
            AbandonLoad();
            ClearTexture();
            _dialog.Status("Default background restored.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _dialog.Status(exception.Message);
        }
    }

    private void ClearTexture()
    {
        RestoreSprite();
        if (_wallpaper)
        {
            Object.Destroy(_wallpaper);
        }

        DestroyTexture(_texture, _animation);
        _wallpaper = null;
        _texture = null;
        _animation = null;
    }

    private static void DestroyTexture(Texture2D texture, GifTexture animation)
    {
        if (animation != null)
        {
            animation.Dispose();
        }
        else if (texture)
        {
            Object.Destroy(texture);
        }
    }

    private void AbandonLoad()
    {
        if (_load != null)
        {
            _ = _load.ContinueWith(task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            _load = null;
        }
    }

    public void Dispose()
    {
        AbandonLoad();
        ClearTexture();
        _dialog?.Dispose();
        _dialog = null;
        _renderer = null;
        _camera = null;
        _colorFilter = null;
    }
}
