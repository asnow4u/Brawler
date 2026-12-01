using UnityEngine;

/// <summary>Supplies the point a scene object aims its spawned projectiles at.</summary>
public interface IAimTarget
{
    /// <summary>The point to aim at. False when there is no target.</summary>
    public bool TryGetAimTarget(out Vector3 point);
}
