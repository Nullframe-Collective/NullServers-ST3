using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace NullServers.Game;

/// <summary>
/// Sends audio sources the mod creates through the game's mixer groups, so the Music and SFX volume sliders in the
/// game settings apply to them. A source without a group plays at full volume no matter what the sliders say.
/// </summary>
internal static class AudioRouting
{
    private static AudioMixerGroup _music;
    private static AudioMixerGroup _effects;
    private static float _retryAt = float.MinValue;

    internal static void Music(AudioSource source) => Route(source, true);

    internal static void Effects(AudioSource source) => Route(source, false);

    private static void Route(AudioSource source, bool music)
    {
        if (!source)
        {
            return;
        }

        Find();
        AudioMixerGroup group = music ? _music : _effects;
        if (group && source.outputAudioMixerGroup != group)
        {
            source.outputAudioMixerGroup = group;
        }
    }

    private static void Find()
    {
        if (_music && _effects || Time.unscaledTime < _retryAt)
        {
            return;
        }

        _retryAt = Time.unscaledTime + 2f;
        foreach (Object item in Resources.FindObjectsOfTypeAll(Il2CppType.Of<AudioMixerGroup>()))
        {
            AudioMixerGroup group = item ? item.TryCast<AudioMixerGroup>() : null;
            if (!group)
            {
                continue;
            }

            bool main = group.audioMixer && group.audioMixer.name == "MainMixer";
            if (group.name.Equals("Music", StringComparison.OrdinalIgnoreCase) && (!_music || main))
            {
                _music = group;
            }
            else if (group.name.Equals("SFX", StringComparison.OrdinalIgnoreCase) && (!_effects || main))
            {
                _effects = group;
            }
        }
    }
}
