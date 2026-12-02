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
/// Alert reaction: fires AlertedEvent and holds still facing the player for the alert pause. Entering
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

    public event Action AlertedEvent;

    /// <summary>Whether an alert was received within the last physics tick and applies to this enemy.</summary>
    private bool HasActiveAlert =>
        Time.fixedTime - lastAlertTime <= Time.fixedDeltaTime * AlertTickTolerance &&
        (alertIgnoresLeash || IsWithinOfHome(alertPosition, disengageRadius));

    private bool IsAlertPaused => Time.time < alertPauseEndTime;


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

    /// <summary>What the enemy does each tick while alerted without sight of the player. Moves toward the player's position.</summary>
    protected virtual void OnAlerted(Vector3 playerPosition)
    {
        MoveTo(playerPosition);
    }

    /// <summary>Alerts every other alertable scene object within the broadcast radius to the player's position.</summary>
    private void Broadcast()
    {
        if (broadcastRadius <= 0f || player == null)
            return;

        Vector3 playerPosition = player.Bounds.center;
        int count = Physics.OverlapSphereNonAlloc(Bounds.center, broadcastRadius, broadcastHits, broadcastMask, QueryTriggerInteraction.Ignore);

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

    /// <summary>Starts the alert pause and fires AlertedEvent.</summary>
    private void StartAlertReaction()
    {
        alertPauseEndTime = Time.time + (cooldownData?.AlertPause?.Roll() ?? 0f);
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
