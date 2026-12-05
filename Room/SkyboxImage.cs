using System.Runtime.InteropServices;
using NullServers.Additional;
using NullServers.Customization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Room;

internal sealed class SkyboxImage : IDisposable
{
    private CancellationTokenSource _cancellation;
    private Task<ImageFile> _download;
    private GifTexture _animation;
    private readonly List<int[]> _faceIndices = new();
    private byte[] _facePixels;
    private string _url;
    private Texture2D _texture;
    private readonly List<Texture2D> _faces = new();
    private Material _material;
    private Texture2D _source;
    private bool _tiled;

    internal string Error { get; private set; }

    internal Material Update(string url, float exposure, bool tiled = false)
    {
        if (_url != url)
        {
            Start(url);
        }

        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        if (_download?.IsCompleted == true)
        {
            FinishDownload();
        }

        bool animated = _animation?.Update(GifTexture.Clock) == true;
        Texture2D texture = _texture;
        if (!texture)
        {
            return null;
        }

        bool prepare = _source != texture || _tiled != tiled;
        if (prepare && !PrepareMaterial(texture, tiled))
        {
            return null;
        }

        if (animated && !prepare && _faces.Count > 0)
        {
            RefreshCubeFaces();
        }

        if (_material && _material.HasProperty("_Exposure"))
        {
            _material.SetFloat("_Exposure", exposure);
        }

        return _material;
    }

    private void Start(string url)
    {
        Dispose();
        _url = url;
        Error = null;

        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        _download = ImageFile.Load(url, _cancellation.Token);
        _download.ContinueWith(task =>
        {
            _ = task.Exception;
        }, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
    }

    private void FinishDownload()
    {
        try
        {
            ImageFile image = _download.GetAwaiter().GetResult();
            if (image.Gif != null)
            {
                _animation = new GifTexture(image.Gif, GifTexture.Clock);
                _texture = _animation.Texture;
                _download = null;
                return;
            }

            _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);

            if (!ImageConversion.LoadImage(_texture, image.Data, false))
            {
                Object.Destroy(_texture);
                _texture = null;
                Error = "The sky URL did not return a supported image.";
            }
        }
        catch (Exception exception)
        {
            if (_texture)
            {
                Object.Destroy(_texture);
            }

            _texture = null;
            Error = Describe("Cannot load sky image", exception);
        }

        _download = null;
    }

    private bool PrepareMaterial(Texture2D texture, bool tiled)
    {
        ReleaseMaterial();
        _source = texture;
        _tiled = tiled;

        try
        {
            Shader panoramic = Shader.Find("Skybox/Panoramic");
            if (!tiled && panoramic)
            {
                _material = new Material(panoramic);
                _material.SetTexture("_MainTex", texture);
                return true;
            }

            Shader shader = Shader.Find("Skybox/6 Sided");
            if (!shader)
            {
                Error = "This game build has no supported image skybox shader.";
                return false;
            }

            _material = new Material(shader);
            if (tiled)
            {
                foreach (string slot in new[] { "_RightTex", "_LeftTex", "_UpTex", "_DownTex", "_FrontTex", "_BackTex" })
                {
                    _material.SetTexture(slot, texture);
                }
            }
            else
            {
                BuildCubeFaces(texture);
            }

            return true;
        }
        catch (Exception exception)
        {
            ReleaseMaterial();
            _source = texture;
            Error = Describe("Cannot prepare sky image", exception);
            return false;
        }
    }

    private void BuildCubeFaces(Texture2D panorama)
    {
        int size = _animation == null ? 256 : 128;
        string[] slots = ["_RightTex", "_LeftTex", "_UpTex", "_DownTex", "_FrontTex", "_BackTex"];
        Color32[] source = panorama.GetPixels32().ToArray();

        for (int face = 0; face < slots.Length; face++)
        {
            if (!_material.HasProperty(slots[face]))
            {
                continue;
            }

            Color32[] colors = new Color32[size * size];
            int[] indices = new int[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector3 direction = CubeDirection(face, (x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    int index = PanoramaIndex(panorama.width, panorama.height, direction);
                    indices[y * size + x] = index;
                    colors[y * size + x] = source[index];
                }
            }

            Texture2D image = new(size, size, TextureFormat.RGBA32, false);
            _faces.Add(image);
            _faceIndices.Add(indices);
            Upload(image, colors);
            image.Apply(false, _animation == null);
            _material.SetTexture(slots[face], image);
        }
    }

    private unsafe void RefreshCubeFaces()
    {
        byte[] source = _animation.Pixels;
        _facePixels ??= new byte[_faceIndices[0].Length * 4];

        for (int face = 0; face < _faces.Count; face++)
        {
            int[] indices = _faceIndices[face];
            for (int pixel = 0; pixel < indices.Length; pixel++)
            {
                int at = indices[pixel] * 4;
                int target = pixel * 4;
                _facePixels[target] = source[at];
                _facePixels[target + 1] = source[at + 1];
                _facePixels[target + 2] = source[at + 2];
                _facePixels[target + 3] = source[at + 3];
            }

            fixed (byte* pixels = _facePixels)
            {
                _faces[face].LoadRawTextureData((IntPtr)pixels, _facePixels.Length);
            }

            _faces[face].Apply(false, false);
        }
    }

    private static Vector3 CubeDirection(int face, float u, float v)
    {
        Vector3 direction = face switch
        {
            0 => new(1f, v, -u),
            1 => new(-1f, v, u),
            2 => new(u, 1f, -v),
            3 => new(u, -1f, v),
            4 => new(u, v, 1f),
            _ => new(-u, v, -1f)
        };

        return direction.normalized;
    }

    private static int PanoramaIndex(int width, int height, Vector3 direction)
    {
        float longitude = Mathf.Atan2(direction.x, direction.z) / (2f * Mathf.PI) + 0.5f;
        float latitude = Mathf.Asin(direction.y) / Mathf.PI + 0.5f;
        int x = Mathf.Clamp((int)(longitude * width), 0, width - 1);
        int y = Mathf.Clamp((int)(latitude * height), 0, height - 1);

        return y * width + x;
    }

    private static string Describe(string context, Exception exception)
    {
        string reason = exception.GetBaseException().Message.Replace("<", "").Replace(">", "");
        return context + ": " + reason.Substring(0, Math.Min(240, reason.Length));
    }

    private static void Upload(Texture2D image, Color32[] colors)
    {
        byte[] bytes = new byte[colors.Length * 4];
        for (int index = 0; index < colors.Length; index++)
        {
            bytes[index * 4] = colors[index].r;
            bytes[index * 4 + 1] = colors[index].g;
            bytes[index * 4 + 2] = colors[index].b;
            bytes[index * 4 + 3] = colors[index].a;
        }

        GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            image.LoadRawTextureData(handle.AddrOfPinnedObject(), bytes.Length);
        }
        finally
        {
            handle.Free();
        }
    }

    private void ReleaseMaterial()
    {
        if (_material)
        {
            Object.Destroy(_material);
        }

        foreach (Texture2D face in _faces)
        {
            if (face)
            {
                Object.Destroy(face);
            }
        }

        _faces.Clear();
        _faceIndices.Clear();
        _facePixels = null;
        _material = null;
        _source = null;
    }

    public void Dispose()
    {
        ReleaseMaterial();
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
        _download = null;

        _animation?.Dispose();
        if (_texture && _animation == null)
        {
            Object.Destroy(_texture);
        }

        _animation = null;

        _texture = null;
        _url = null;
    }
}
