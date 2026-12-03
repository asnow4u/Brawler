using UnityEngine;

/// <summary>
/// Movement for the enemy: reads the movement handlers' state, finds the climbable it is on, and holds
/// facing input.
/// </summary>
internal abstract partial class Enemy
{
    // Distance from a climbable's X within which the enemy counts as being on it, in world units.
    private const float OnClimbableTolerance = 0.3f;

    // Optional Components
    private IActionState actionState;
    private IMovementAction movementAction;

    // Horizontal input applied for one tick in place of the nav agent's. Zero when unused.
    private float faceDirection;

    protected bool IsGrounded => actionState == null || actionState.CurGroundedState == GroundedState.Grounded;
    protected bool IsClimbing => movementAction != null && movementAction.CurMovementState == MovementState.Climb;
    private bool IsInHitStun => actionState != null && actionState.CurActionState == ActionState.HitStun;

    /// <summary>The climbable the enemy is climbing, closest in X to its center. Null when not climbing.</summary>
    protected Climbable CurrentClimbable
    {
        get
        {
            if (!IsClimbing)
                return null;

            Climbable closest = null;
            float closestDistance = OnClimbableTolerance;

            for (int i = 0; i < Climbable.Active.Count; i++)
            {
                Climbable climbable = Climbable.Active[i];
                float distance = Mathf.Abs(climbable.X - Bounds.center.x);

                if (distance > closestDistance)
                    continue;

                closestDistance = distance;
                closest = climbable;
            }

            return closest;
        }
    }


    private void InitializeMovement()
    {
        actionState = GetComponent<IActionState>();
        movementAction = GetComponent<IMovementAction>();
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
