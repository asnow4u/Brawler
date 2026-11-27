using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Plays the background music loop. One per game: a second instance destroys itself.
/// Survives scene loads so music does not restart between rooms.
/// </summary>
public class AudioManager : MonoBehaviour
{
    [Header("Music")]
    [Tooltip("Looping music clip played on start.")]
    [SerializeField] private AudioClip musicLoop;
    [Tooltip("Music volume, 0 to 1.")]
    [Range(0f, 1f)]
    [SerializeField] private float musicVolume = 1f;
    [Tooltip("Mixer group for music. Plays straight to the listener when empty.")]
    [SerializeField] private AudioMixerGroup musicMixerGroup;
    [Tooltip("Start the music loop as soon as the manager starts.")]
    [SerializeField] private bool playOnStart = true;

    /// <summary>The active manager, or null before one has started.</summary>
    public static AudioManager Instance { get; private set; }

    /// <summary>Whether music is playing.</summary>
    public bool IsMusicPlaying => musicSource != null && musicSource.isPlaying;

    private AudioSource musicSource;


    #region Initialize

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        musicSource.priority = 0;
        musicSource.volume = musicVolume;
        musicSource.outputAudioMixerGroup = musicMixerGroup;
    }

    private void Start()
    {
        if (playOnStart)
            PlayMusic(musicLoop);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnValidate()
    {
        if (musicSource != null)
            musicSource.volume = musicVolume;
    }

    #endregion


    #region Music

    /// <summary>Plays the clip as a loop from the start. Does nothing if it is already playing.</summary>
    public void PlayMusic(AudioClip clip)
    {
        if (clip == null)
        {
            Debug.LogWarning("AudioManager has no music clip to play.", gameObject);
            return;
        }

        if (musicSource.clip == clip && musicSource.isPlaying)
            return;

        musicSource.clip = clip;
        musicSource.Play();
    }

    /// <summary>Stops the music.</summary>
    public void StopMusic()
    {
        musicSource.Stop();
    }

    /// <summary>Sets the music volume, 0 to 1.</summary>
    public void SetMusicVolume(float volume)
    {
        musicVolume = Mathf.Clamp01(volume);
        musicSource.volume = musicVolume;
    }

    #endregion
}
