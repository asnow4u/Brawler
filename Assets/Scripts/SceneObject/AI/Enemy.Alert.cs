using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Alerts for the enemy: the player's position supplied by another source. An alert stays active for one
/// physics tick, so sources send it every tick. Without ignore leash, an alert outside the disengage
/// radius of home is not active.
///
/// Broadcasting: alerts every other alertable scene object within the broadcast radius to the player's
/// position, respecting their leash. Unaffected by the environment.
///
/// Alert reaction: started on becoming aware from Idle, Searching or Returning once the enemy has been
/// unaware for the alert rearm time. Fires AlertedEvent, holds still facing the player for the alert
/// pause and delays action recovery until the pause ends. Alerts that ignore the leash skip it. Entering
/// hitstun ends the pause.
/// </summary>
internal abstract partial class Enemy
{
    private const float AlertTickTolerance = 1.5f;

    private float lastAlertTime = float.NegativeInfinity;
    private Vector3 alertPosition;
    private bool alertIgnoresLeash;

    private int broadcastMask;
    private readonly Collider[] broadcastHits = new Collider[32];
    private readonly HashSet<IAlertable> broadcastTargets = new HashSet<IAlertable>();

    private float alertPauseEndTime;
    private float lastAwareTime = float.NegativeInfinity;

    public event Action AlertedEvent;

    /// <summary>Whether an alert was received within the last physics tick and applies to this enemy.</summary>
    private bool HasActiveAlert =>
        Time.fixedTime - lastAlertTime <= Time.fixedDeltaTime * AlertTickTolerance &&
        (alertIgnoresLeash || IsWithinOfHome(alertPosition, behaviorData.DisengageRadius));

    private bool IsAlertPaused => Time.time < alertPauseEndTime;

    private bool IsAlertReactionRearmed => Time.time - lastAwareTime >= behaviorData.AlertRearmTime;


    private void InitializeAlert()
    {
        broadcastMask = LayerMask.GetMask("SceneObject");
    }

    /// <summary>Records the player's position. Ignore leash holds for the tick once any alert in it sets it.</summary>
    public void Alert(Vector3 playerPosition, bool ignoreLeash)
    {
        if (lastAlertTime != Time.fixedTime)
            alertIgnoresLeash = false;

        lastAlertTime = Time.fixedTime;
        alertPosition = playerPosition;
        alertIgnoresLeash |= ignoreLeash;
    }

    /// <summary>Alerts every other alertable scene object within the broadcast radius to the player's position.</summary>
    private void Broadcast()
    {
        if (behaviorData.BroadcastRadius <= 0f || player == null)
            return;

        Vector3 playerPosition = player.Bounds.center;
        int count = Physics.OverlapSphereNonAlloc(Bounds.center, behaviorData.BroadcastRadius, broadcastHits, broadcastMask, QueryTriggerInteraction.Ignore);

        broadcastTargets.Clear();

        for (int i = 0; i < count; i++)
        {
            Rigidbody body = broadcastHits[i].attachedRigidbody;

            if (body == null || body == rb || !body.TryGetComponent(out IAlertable alertable) || !broadcastTargets.Add(alertable))
                continue;

            alertable.Alert(playerPosition, false);
        }
    }


    #region Reaction

    /// <summary>Records that the enemy is aware of the player this tick.</summary>
    private void MarkAware()
    {
        lastAwareTime = Time.time;
    }

    /// <summary>Starts the alert pause, delays action recovery until it ends and fires AlertedEvent.</summary>
    private void StartAlertReaction()
    {
        alertPauseEndTime = Time.time + (cooldownData?.AlertPause?.Roll() ?? 0f);
        DelayRecoveryUntil(alertPauseEndTime);
        AlertedEvent?.Invoke();
    }

    private void EndAlertPause()
    {
        alertPauseEndTime = 0f;
    }

    /// <summary>Holds still facing the player's last known position.</summary>
    private void HoldAlertPause()
    {
        StopMoving();

        if (!IsFacing(lastKnownPlayerPosition))
            FaceToward(lastKnownPlayerPosition);
    }

    #endregion
}
