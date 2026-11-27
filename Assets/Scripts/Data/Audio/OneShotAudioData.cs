using UnityEngine;
using UnityEngine.Audio;

/// <summary>Base for audio entries that play a single clip as a one shot.</summary>
public abstract class OneShotAudioData : AudioData
{
    [Tooltip("Clip played each time.")]
    public AudioClip Clip;

    [Tooltip("Playback volume, 0 to 1.")]
    [Range(0f, 1f)]
    public float Volume = 1f;

    [Tooltip("Mixer group the clip plays through. Plays straight to the listener when empty.")]
    public AudioMixerGroup MixerGroup;
}
