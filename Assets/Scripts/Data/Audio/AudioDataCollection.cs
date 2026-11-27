using System;
using UnityEngine;

[CreateAssetMenu(fileName = "Audio", menuName = "ScriptableObjects/SceneObject/Audio/Collection")]
public class AudioDataCollection : ScriptableObject
{
    [Tooltip("Played when the weapon hitboxes are enabled. Requires an IAttackHitBoxHandler.")]
    public SwingAudioData Swing;
    [Tooltip("Played when an attack connects, once per frame. Requires an IAttackHitBoxHandler.")]
    public HitAudioData Hit;

    #region Editor Updating

    public event Action OnChangedEvent;

    #if UNITY_EDITOR

        private void OnValidate()
        {
            if (Application.isPlaying)
                OnChangedEvent?.Invoke();
        }

    #endif

    #endregion
}
