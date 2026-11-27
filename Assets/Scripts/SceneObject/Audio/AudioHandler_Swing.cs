using UnityEngine;

public partial class AudioHandler
{
    private const string SwingGroupName = "Swing";

    private SwingAudioData swingData;
    private AudioSource swingSource;


    /// <summary>Creates the swing audio source under Audio/Swing when there is swing data and an IAttackHitBoxHandler.</summary>
    private void SetupSwing()
    {
        SwingAudioData data = audioData.Swing;
        if (data == null || data.Clip == null || attackHitBoxHandler == null)
            return;

        swingData = data;
        swingSource = CreateOneShotSource(GetAudioGroup(SwingGroupName), data);

        attackHitBoxHandler.HitBoxsEnabledEvent += OnHitBoxsEnabled;
    }

    private void TeardownSwing()
    {
        if (swingData == null)
            return;

        attackHitBoxHandler.HitBoxsEnabledEvent -= OnHitBoxsEnabled;
        DestroySource(swingSource);

        swingSource = null;
        swingData = null;
    }

    /// <summary>Plays the swing clip.</summary>
    private void OnHitBoxsEnabled()
    {
        PlayOneShot(swingSource, swingData);
    }
}
