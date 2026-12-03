using UnityEngine;

/// <summary>
/// Movement for the enemy: reads the movement handlers' state and holds facing input.
/// </summary>
internal abstract partial class Enemy
{
    // Optional Components
    private IActionState actionState;

    // Horizontal input applied for one tick in place of the nav agent's. Zero when unused.
    private float faceDirection;

    protected bool IsGrounded => actionState == null || actionState.CurGroundedState == GroundedState.Grounded;
    private bool IsInHitStun => actionState != null && actionState.CurActionState == ActionState.HitStun;


    private void InitializeMovement()
    {
        actionState = GetComponent<IActionState>();
    }


    #region Facing

    /// <summary>Holds horizontal input toward the target for this tick, turning the enemy to face it.</summary>
    protected void FaceToward(Vector3 target)
    {
        faceDirection = target.x >= Bounds.center.x ? 1f : -1f;
    }

    protected bool IsFacing(Vector3 target)
    {
        return (target.x >= Bounds.center.x) == IsFacingRightDirection;
    }

    #endregion
}
