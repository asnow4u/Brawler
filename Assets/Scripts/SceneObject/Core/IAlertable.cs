using System;
using UnityEngine;

/// <summary>Receives the player's position from an alert source.</summary>
public interface IAlertable
{
    /// <summary>Fires when the receiver becomes alert to the player in a way that is shown.</summary>
    public event Action AlertedEvent;

    /// <summary>
    /// Gives the player's current position for this physics tick. With ignore leash, the alert applies
    /// regardless of the receiver's distance from home.
    /// </summary>
    public void Alert(Vector3 playerPosition, bool ignoreLeash);
}
