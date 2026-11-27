using UnityEngine;

public partial class AudioHandler
{
    private const string HitGroupName = "Hit";

    private HitAudioData hitData;
    private AudioSource hitSource;
    private int lastHitFrame = -1;


    /// <summary>Creates the hit audio source under Audio/Hit when there is hit data and an IAttackHitBoxHandler.</summary>
    private void SetupHit()
    {
        HitAudioData data = audioData.Hit;
        if (data == null || data.Clip == null || attackHitBoxHandler == null)
            return;

        hitData = data;
        hitSource = CreateOneShotSource(GetAudioGroup(HitGroupName), data);

        attackHitBoxHandler.OnHitConnected += OnHitConnected;
    }

    private void TeardownHit()
    {
        if (hitData == null)
            return;

        attackHitBoxHandler.OnHitConnected -= OnHitConnected;
        DestroySource(hitSource);

        hitSource = null;
        hitData = null;
    }

    /// <summary>Plays the hit clip, at most once per frame.</summary>
    private void OnHitConnected(HitSenderData senderData)
    {
        if (lastHitFrame == Time.frameCount)
            return;

        lastHitFrame = Time.frameCount;
        PlayOneShot(hitSource, hitData);
    }
}
