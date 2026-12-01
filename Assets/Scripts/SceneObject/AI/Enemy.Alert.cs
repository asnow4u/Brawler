using UnityEngine;

/// <summary>
/// Alerts for the enemy: the player's position supplied by another source. An alert stays active for one
/// physics tick, so sources send it every tick. Without ignore leash, an alert outside the disengage
/// radius of home is not active.
/// </summary>
internal abstract partial class Enemy
{
    private const float AlertTickTolerance = 1.5f;

    private float lastAlertTime = float.NegativeInfinity;
    private Vector3 alertPosition;
    private bool alertIgnoresLeash;

    /// <summary>Whether an alert was received within the last physics tick and applies to this enemy.</summary>
    private bool HasActiveAlert =>
        Time.fixedTime - lastAlertTime <= Time.fixedDeltaTime * AlertTickTolerance &&
        (alertIgnoresLeash || IsWithinOfHome(alertPosition, disengageRadius));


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
}
