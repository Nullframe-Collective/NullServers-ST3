using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using NullServers.Game;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal static unsafe class ToolSounds
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSpan
    {
        internal void* Data;
        internal int Length;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr ConstructCall();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CreateCall(
        IntPtr clip,
        ref NativeSpan name,
        int samples,
        int channels,
        int rate,
        [MarshalAs(UnmanagedType.I1)] bool stream);

    private static readonly ConstructCall Construct = IL2CPP.ResolveICall<ConstructCall>("UnityEngine.AudioClip::Construct_Internal_Injected");
    private static readonly CreateCall CreateSound = IL2CPP.ResolveICall<CreateCall>("UnityEngine.AudioClip::CreateUserSound_Injected");
    private static GameObject _root;
    private static AudioSource _source;
    private static readonly AudioClip[] Clips = new AudioClip[3];
    private static readonly AudioClip.PCMReaderCallback[] Readers = new AudioClip.PCMReaderCallback[3];

    internal static void Play(HandTool tool)
    {
        if (!_root)
        {
            _root = new GameObject("NullFrameToolSounds");
            Object.DontDestroyOnLoad(_root);
            _source = _root.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0.22f;
        }

        AudioRouting.Effects(_source);

        int kind = tool switch
        {
            HandTool.Select or HandTool.Duplicate => 0,
            HandTool.Weld or HandTool.Rope => 1,
            _ => 2
        };
        if (!Clips[kind])
        {
            Clips[kind] = Create(kind);
        }

        _source.PlayOneShot(Clips[kind]);
    }

    private static AudioClip Create(int kind)
    {
        const int rate = 24000;
        int samples = kind == 1 ? 3840 : 2160;
        int offset = 0;
        Readers[kind] = DelegateSupport.ConvertDelegate<AudioClip.PCMReaderCallback>(new Action<Il2CppStructArray<float>>(data =>
        {
            for (int i = 0; i < data.Length; i++)
            {
                float t = offset++ / (float)rate;
                float duration = samples / (float)rate;
                float envelope = Mathf.Min(1f, t * 300f) * Mathf.Max(0f, 1f - t / duration);
                float frequency = kind switch
                {
                    0 => 1050f,
                    1 => 1700f - t * 5000f,
                    _ => 700f + t * 3500f
                };
                data[i] = Mathf.Sin(t * frequency * Mathf.PI * 2f) * envelope * 0.5f;
            }
        }));
        IntPtr handle = Construct();
        AudioClip clip = new(IL2CPP.il2cpp_gchandle_get_target(handle));
        clip.m_PCMReaderCallback = Readers[kind];
        string name = "NullFrameToolCue-" + kind;
        fixed (char* text = name)
        {
            NativeSpan span = new()
            {
                Data = text,
                Length = name.Length
            };
            CreateSound(clip.m_CachedPtr, ref span, samples, 1, rate, false);
        }

        return clip;
    }

    internal static void Clear()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }

        _root = null;
        _source = null;
        for (int i = 0; i < Clips.Length; i++)
        {
            if (Clips[i])
            {
                Object.Destroy(Clips[i]);
            }

            Clips[i] = null;
            Readers[i] = null;
        }
    }
}
