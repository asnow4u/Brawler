using System;
using UnityEngine;

public partial class InputMovementHandler
{
    [Header("Climb")]
    private const float climbReGrabLockoutDuration = 0.3f;
    private bool isClimbing = false;
    private Rope curRope;
    private Rope climbCandidateRope;
    private float lastClimbReleaseTime = -100f;
    private float movementAnimationSpeedScale = 1f;
    private readonly Collider[] ropeOverlapResults = new Collider[4];

    public event Action<float> MovementAnimationSpeedScaleChangedEvent;


    #region Movement Conditions

    private bool climbAllowed => curMovementData.ClimbValid &&
                                 verticalInfluence > 0 &&
                                 actionState.CurActionState <= ActionState.Moving &&
                                 Time.time >= lastClimbReleaseTime + climbReGrabLockoutDuration &&
                                 TryFindRope(out climbCandidateRope);

    private bool climbJumpOffAllowed => jumpRequested && jumpInputAvailable;

    #endregion


    /// <summary>Returns the rope overlapping this object's bounds whose X is closest to the bounds center.</summary>
    private bool TryFindRope(out Rope rope)
    {
        rope = null;

        Bounds bounds = sceneObject.Bounds;
        int count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents, ropeOverlapResults, Quaternion.identity,
                                               LayerMask.GetMask("Climbable"), QueryTriggerInteraction.Collide);

        float closestDistance = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            if (!ropeOverlapResults[i].TryGetComponent(out Rope candidate))
                continue;

            float distance = Mathf.Abs(candidate.X - bounds.center.x);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                rope = candidate;
            }
        }

        return rope != null;
    }

    /// <summary>Attaches to the rope: snaps to its X, stops all velocity and holds the climb clip still.</summary>
    private void BeginClimb(Rope rope)
    {
        EndDash();
        EndFastFall();

        isClimbing = true;
        curRope = rope;

        rb.linearVelocity = Vector3.zero;
        SnapToRopeX();
        SetMovementAnimationSpeedScale(0f);
    }

    /// <summary>Detaches from the rope and starts the re-grab lockout.</summary>
    private void ReleaseClimb()
    {
        if (!isClimbing)
            return;

        isClimbing = false;
        curRope = null;
        lastClimbReleaseTime = Time.time;
        SetMovementAnimationSpeedScale(1f);
    }

    /// <summary>Moves along the rope at ClimbSpeed by vertical input, stopping at the rope top. Jump hops off, climbing down onto ground or past the rope bottom lets go. Held in place while attacking.</summary>
    private void UpdateClimbMovement()
    {
        if (curRope == null)
        {
            ReleaseClimb();
            SetCurrentMoveState(MovementState.Null);
            return;
        }

        if (actionState.CurActionState == ActionState.Attacking)
        {
            rb.linearVelocity = Vector3.zero;
            SnapToRopeX();
            SetMovementAnimationSpeedScale(0f);
            return;
        }

        if (climbJumpOffAllowed)
        {
            JumpOffRope();
            return;
        }

        Bounds bounds = sceneObject.Bounds;
        float climbSpeed = curMovementData.ClimbSpeed;
        float yVelocity = verticalInfluence * climbSpeed;

        if (yVelocity < 0 && (actionState.CurGroundedState == GroundedState.Grounded || bounds.min.y <= curRope.Bottom))
        {
            ReleaseClimb();
            SetCurrentMoveState(MovementState.Null);
            return;
        }

        if (yVelocity > 0)
        {
            float maxYVelocity = Mathf.Max(0f, (curRope.Top - bounds.max.y) / Time.fixedDeltaTime);
            yVelocity = Mathf.Min(yVelocity, maxYVelocity);
        }

        rb.linearVelocity = new Vector3(0f, yVelocity, 0f);
        SnapToRopeX();
        SetMovementAnimationSpeedScale(yVelocity / climbSpeed);
    }

    /// <summary>Lets go with a hop toward the held horizontal input, or the facing direction when none is held.</summary>
    private void JumpOffRope()
    {
        ConsumeBufferedJump();
        ReleaseClimb();

        float direction = horizontalInfluence != 0 ? Mathf.Sign(horizontalInfluence) : (sceneObject.IsFacingRightDirection ? 1f : -1f);

        if (direction > 0 && !sceneObject.IsFacingRightDirection || direction < 0 && sceneObject.IsFacingRightDirection)
            sceneObject.TurnAround();

        rb.linearVelocity = new Vector3(direction * curMovementData.MaxAerialXVelocity, curMovementData.ClimbJumpOffVelocity, 0f);
        jumpInputAvailable = false;

        SetCurrentMoveState(MovementState.Null);
    }

    private void SnapToRopeX()
    {
        float xOffset = curRope.X - sceneObject.Bounds.center.x;
        if (Mathf.Abs(xOffset) > 0.0001f)
            transform.position += new Vector3(xOffset, 0f, 0f);
    }

    /// <summary>Scales the playback speed of the current movement clip. Negative plays it in reverse.</summary>
    private void SetMovementAnimationSpeedScale(float scale)
    {
        if (Mathf.Approximately(scale, movementAnimationSpeedScale))
            return;

        movementAnimationSpeedScale = scale;
        MovementAnimationSpeedScaleChangedEvent?.Invoke(scale);
    }
}
