using System;
using UnityEngine;

/// <summary>A killable that is moved to a respawn position instead of being destroyed.</summary>
public interface IRespawnable : IKillable
{
    /// <summary>Fires after the object is moved to its respawn position. Handlers reset their own state.</summary>
    public event Action RespawnedEvent;

    /// <summary>Moves the object to the position with no velocity and fires RespawnedEvent.</summary>
    public void Respawn(Vector3 position);
}
