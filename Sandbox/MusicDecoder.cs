using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace NullServers.Sandbox;

internal sealed unsafe class MusicDecoder : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSpan
    {
        internal void* Data;
        internal int Length;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr DecodeCall(IntPtr handler, ref NativeSpan url,
        [MarshalAs(UnmanagedType.I1)] bool stream, [MarshalAs(UnmanagedType.I1)] bool compressed, AudioType type);

    private static readonly DecodeCall Decode = IL2CPP.ResolveICall<DecodeCall>(
        "UnityEngine.Networking.WebRequestWWW::InternalCreateAudioClipUsingDH_Injected");

    private readonly WWW _request;
    private readonly string _url;
    private readonly AudioType _type;
    private readonly float _deadline;

    internal MusicDecoder(string path, AudioType type)
    {
        _url = new Uri(path).AbsoluteUri;
        _type = type;
        _request = new WWW(_url);
        _deadline = Time.unscaledTime + 30f;
    }

    internal bool Ready => !_request.keepWaiting || Time.unscaledTime >= _deadline;

    internal AudioClip Finish()
    {
        if (_request.keepWaiting)
        {
            throw new TimeoutException("Audio decoding timed out.");
        }

        if (!string.IsNullOrEmpty(_request.error))
        {
            throw new InvalidDataException(_request.error);
        }

        fixed (char* text = _url)
        {
            NativeSpan span = new()
            {
                Data = text,
                Length = _url.Length
            };
            IntPtr handle = Decode(_request._uwr.downloadHandler.m_Ptr, ref span, false, true, _type);
            IntPtr target = handle == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_gchandle_get_target(handle);
            if (target == IntPtr.Zero)
            {
                throw new InvalidDataException("Unity did not return an audio clip.");
            }

            return new AudioClip(target);
        }
    }

    public void Dispose() => _request.Dispose();
}
