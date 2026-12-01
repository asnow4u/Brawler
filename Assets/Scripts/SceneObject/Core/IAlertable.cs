using UnityEngine;

/// <summary>Receives the player's position from an alert source.</summary>
public interface IAlertable
{
    /// <summary>
    /// Gives the player's current position for this physics tick. With ignore leash, the alert applies
    /// regardless of the receiver's distance from home.
    /// </summary>
    public void Alert(Vector3 playerPosition, bool ignoreLeash);
}
