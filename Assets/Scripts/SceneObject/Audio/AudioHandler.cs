using System;
using UnityEngine;

/// <summary>
/// Builds and runs the scene object's sounds from an AudioDataCollection.
/// Each sound is set up only when its data entry and its source handler exist.
/// Audio sources live under the "Audio" child of this object, one group per sound.
/// </summary>
public partial class AudioHandler : MonoBehaviour, IAudio
{
    private const string AudioRootName = "Audio";

    [Flags]
    private enum AudioGroup
    {
        None = 0,
        Swing = 1 << 0,
        Hit = 1 << 1,
        All = Swing | Hit
    }

    [Tooltip("Audio data for this scene object. Entries left empty are not set up.")]
    [SerializeField] private AudioDataCollection audioData;

    private IAttackHitBoxHandler attackHitBoxHandler;

    private Transform audioRoot;
    private AudioGroup dirtyGroups;


    #region Initialize

    private void Awake()
    {
        attackHitBoxHandler = GetComponent<IAttackHitBoxHandler>();

        SetupAudio(AudioGroup.All);
        SubscribeToDataChanges();
    }

    private void OnDestroy()
    {
        UnsubscribeFromDataChanges();
        TeardownAudio(AudioGroup.All);
    }

    private void SetupAudio(AudioGroup groups)
    {
        if (audioData == null)
            return;

        if ((groups & AudioGroup.Swing) != 0) SetupSwing();
        if ((groups & AudioGroup.Hit) != 0) SetupHit();
    }

    private void TeardownAudio(AudioGroup groups)
    {
        if ((groups & AudioGroup.Swing) != 0) TeardownSwing();
        if ((groups & AudioGroup.Hit) != 0) TeardownHit();
    }

    #endregion


    #region Hierarchy

    /// <summary>Returns the "Audio" child of this object, creating it when missing.</summary>
    private Transform GetAudioRoot()
    {
        if (audioRoot != null)
            return audioRoot;

        audioRoot = transform.Find(AudioRootName);
        if (audioRoot == null)
            audioRoot = CreateChild(transform, AudioRootName);

        return audioRoot;
    }

    /// <summary>Returns the named group under the audio root, creating it when missing.</summary>
    private Transform GetAudioGroup(string groupName)
    {
        Transform root = GetAudioRoot();
        Transform group = root.Find(groupName);
        return group != null ? group : CreateChild(root, groupName);
    }

    private static Transform CreateChild(Transform parent, string childName)
    {
        Transform child = new GameObject(childName).transform;
        child.SetParent(parent, false);
        child.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        child.localScale = Vector3.one;
        return child;
    }

    /// <summary>Adds a 2D one shot audio source to the group, routed to the data's mixer group.</summary>
    private static AudioSource CreateOneShotSource(Transform group, OneShotAudioData data)
    {
        AudioSource source = group.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = data.MixerGroup;
        return source;
    }

    /// <summary>Plays the data's clip on the source at the data's volume, without cutting off clips already playing.</summary>
    private static void PlayOneShot(AudioSource source, OneShotAudioData data)
    {
        if (source == null || data.Clip == null)
            return;

        source.PlayOneShot(data.Clip, data.Volume);
    }

    private static void DestroySource(AudioSource source)
    {
        if (source != null)
            Destroy(source);
    }

    #endregion


    #region Update

    private void Update()
    {
        if (dirtyGroups != AudioGroup.None)
            RebuildDirtyAudio();
    }

    #endregion


    #region Runtime Data Change

    private AudioDataCollection subscribedCollection;
    private SwingAudioData subscribedSwing;
    private HitAudioData subscribedHit;

    private void SubscribeToDataChanges()
    {
        #if UNITY_EDITOR
        subscribedCollection = audioData;
        if (subscribedCollection == null) return;

        subscribedCollection.OnChangedEvent += OnCollectionChanged;
        SubscribeToEntries();
        #endif
    }

    private void UnsubscribeFromDataChanges()
    {
        #if UNITY_EDITOR
        if (subscribedCollection == null) return;

        subscribedCollection.OnChangedEvent -= OnCollectionChanged;
        UnsubscribeFromEntries();
        subscribedCollection = null;
        #endif
    }

    private void SubscribeToEntries()
    {
        #if UNITY_EDITOR
        subscribedSwing = audioData.Swing;
        subscribedHit = audioData.Hit;

        if (subscribedSwing != null) subscribedSwing.OnChangedEvent += OnSwingDataChanged;
        if (subscribedHit != null)   subscribedHit.OnChangedEvent   += OnHitDataChanged;
        #endif
    }

    private void UnsubscribeFromEntries()
    {
        #if UNITY_EDITOR
        if (subscribedSwing != null) subscribedSwing.OnChangedEvent -= OnSwingDataChanged;
        if (subscribedHit != null)   subscribedHit.OnChangedEvent   -= OnHitDataChanged;

        subscribedSwing = null;
        subscribedHit = null;
        #endif
    }

    private void OnCollectionChanged()
    {
        #if UNITY_EDITOR
        UnsubscribeFromEntries();
        SubscribeToEntries();
        #endif

        dirtyGroups = AudioGroup.All;
    }

    private void OnSwingDataChanged() => dirtyGroups |= AudioGroup.Swing;
    private void OnHitDataChanged()   => dirtyGroups |= AudioGroup.Hit;

    /// <summary>Tears down and sets up every sound whose data changed since the last frame.</summary>
    private void RebuildDirtyAudio()
    {
        AudioGroup groups = dirtyGroups;
        dirtyGroups = AudioGroup.None;

        TeardownAudio(groups);
        SetupAudio(groups);
    }

    #endregion
}
