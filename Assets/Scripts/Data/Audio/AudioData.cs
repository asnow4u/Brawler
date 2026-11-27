using System;
using UnityEngine;

/// <summary>Base for the audio entries held by an AudioDataCollection.</summary>
public abstract class AudioData : ScriptableObject
{
    #region Editor Updating

    public event Action OnChangedEvent;

    #if UNITY_EDITOR

        protected virtual void OnValidate()
        {
            if (Application.isPlaying)
                OnChangedEvent?.Invoke();
        }

    #endif

    #endregion
}
