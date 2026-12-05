using Il2Cpp;
using NullServers.Additional;
using UnityEngine;

namespace NullServers.Customization;

internal sealed class GifTexture : IDisposable
{
    private readonly GifImage _image;
    private readonly double _started;
    private int _frame = -1;

    internal Texture2D Texture { get; }

    internal static double Clock => NetBootstrap.Current?.Network is { } network
        && (network.ServerManager.Started || network.ClientManager.Started)
        ? Sandbox.RoomMusic.Clock : Time.unscaledTimeAsDouble;

    internal long Bytes => _image.Bytes + (long)_image.Width * _image.Height * 8;
    internal byte[] Pixels => _image.Frames[Math.Max(0, _frame)].Pixels;

    internal GifTexture(GifImage image, double clock)
    {
        _image = image;
        _started = Time.unscaledTimeAsDouble;
        Texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false);
        Update(clock);
    }

    internal unsafe bool Update(double clock)
    {
        int frame = _image.FrameAt(_image.Loops == 0 ? clock : Time.unscaledTimeAsDouble - _started);
        if (_frame == frame)
        {
            return false;
        }

        byte[] pixels = _image.Frames[frame].Pixels;
        fixed (byte* data = pixels)
        {
            Texture.LoadRawTextureData((IntPtr)data, pixels.Length);
        }

        Texture.Apply(false, false);
        _frame = frame;
        return true;
    }

    public void Dispose()
    {
        if (Texture)
        {
            UnityEngine.Object.Destroy(Texture);
        }
    }
}
