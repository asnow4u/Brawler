using System;
using UnityEngine;

public partial class InputMovementHandler
{
    [Header("Climb")]
    private const float climbReGrabLockoutDuration = 0.3f;
    // Time after grabbing before touching the ground lets go, so a grab from the top is not released at once.
    private const float climbGroundReleaseDelay = 0.15f;
    // Horizontal reach past the bounds for grabbing a climbable's top from beside it.
    private const float climbTopGrabReach = 0.5f;
    // Height above the feet a climbable's top may be and still be grabbed from above.
    private const float climbTopGrabAbove = 0.25f;
    // Distance past the bounds at which a surface is looked for when mounting off a climbable.
    private const float climbMountProbeOffset = 0.5f;

    private bool isClimbing = false;
    private Climbable curClimbable;
    private Climbable climbCandidate;
    private float lastClimbReleaseTime = -100f;
    private float climbStartTime;
    private float movementAnimationSpeedScale = 1f;
    private readonly Collider[] climbableOverlapResults = new Collider[8];

    public event Action<float> MovementAnimationSpeedScaleChangedEvent;


    #region Movement Conditions

    private bool climbAllowed => curMovementData.ClimbValid &&
                                 actionState.CurActionState <= ActionState.Moving &&
                                 Time.time >= lastClimbReleaseTime + climbReGrabLockoutDuration &&
                                 ((verticalInfluence > 0 && TryFindClimbable(out climbCandidate)) ||
                                  (verticalInfluence < 0 && actionState.CurGroundedState == GroundedState.Grounded && TryFindClimbableBelow(out climbCandidate)));

    private bool climbJumpOffAllowed => jumpRequested && jumpInputAvailable;

    private bool climbMountAllowed => curMovementData.LedgeClimbValid && horizontalInfluence != 0;

    #endregion


    #region Finding

    /// <summary>Returns the climbable overlapping this object's bounds whose X is closest to the bounds center.</summary>
    private bool TryFindClimbable(out Climbable climbable)
    {
        Bounds bounds = sceneObject.Bounds;

        return TryFindClosestClimbable(bounds.center, bounds.extents, bounds.center.x, float.NegativeInfinity, float.PositiveInfinity, out climbable);
    }

    /// <summary>
    /// Returns the climbable whose top is level with the feet, within reach to either side, closest in X.
    /// Used to grab a climbable from above by holding down.
    /// </summary>
    private bool TryFindClimbableBelow(out Climbable climbable)
    {
        Bounds bounds = sceneObject.Bounds;

        float feetY = bounds.min.y;
        float lowestTop = feetY - bounds.size.y * 0.5f;
        float highestTop = feetY + climbTopGrabAbove;

        Vector3 center = new Vector3(bounds.center.x, (lowestTop + highestTop) * 0.5f, bounds.center.z);
        Vector3 extents = new Vector3(bounds.extents.x + climbTopGrabReach, (highestTop - lowestTop) * 0.5f, bounds.extents.z);

        return TryFindClosestClimbable(center, extents, bounds.center.x, lowestTop, highestTop, out climbable);
    }

    /// <summary>The climbable overlapping the box with its top between the given heights, closest in X to the given X.</summary>
    private bool TryFindClosestClimbable(Vector3 center, Vector3 extents, float x, float minTop, float maxTop, out Climbable climbable)
    {
        climbable = null;

        int count = Physics.OverlapBoxNonAlloc(center, extents, climbableOverlapResults, Quaternion.identity,
                                               LayerMask.GetMask("Climbable"), QueryTriggerInteraction.Collide);

        float closestDistance = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            if (!climbableOverlapResults[i].TryGetComponent(out Climbable candidate))
                continue;

            if (candidate.Top < minTop || candidate.Top > maxTop)
                continue;

            float distance = Mathf.Abs(candidate.X - x);

            if (distance < closestDistance)
            {
                closestDistance = distance;
                climbable = candidate;
            }
        }

        return climbable != null;
    }

    /// <summary>
    /// Finds an environment surface beside the climber in the given direction, low enough to ledge climb
    /// onto and with standing room above, and sets the ledge climb positions onto it.
    /// </summary>
    private bool TryFindMountSurface(int dirX)
    {
        Bounds bounds = sceneObject.Bounds;
        int mask = LayerMask.GetMask("Environment");

        float height = bounds.size.y;
        float probeX = bounds.center.x + dirX * (bounds.extents.x + climbMountProbeOffset);
        float probeTopY = bounds.max.y - height * requiredLedgeClimbPercentage;

        Vector3 origin = new Vector3(probeX, probeTopY, bounds.center.z);

        if (Physics.CheckSphere(origin, 0.01f, mask, QueryTriggerInteraction.Ignore))
            return false;

        if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, probeTopY - bounds.min.y, mask, QueryTriggerInteraction.Ignore))
            return false;

        if (hit.normal.y < 0.7f)
            return false;

        float surfaceY = hit.point.y;

        if (Physics.Raycast(new Vector3(probeX, surfaceY + 0.05f, bounds.center.z), Vector3.up, height, mask, QueryTriggerInteraction.Ignore))
            return false;

        SetLedgeClimbPositions(surfaceY, dirX);
        return true;
    }

    #endregion


    #region Climbing

    /// <summary>Attaches to the climbable: snaps to its X, stops all velocity and holds the climb clip still.</summary>
    private void BeginClimb(Climbable climbable)
    {
        EndDash();
        EndFastFall();

        isClimbing = true;
        curClimbable = climbable;
        climbStartTime = Time.time;

        rb.linearVelocity = Vector3.zero;
        SnapToClimbableX();
        SetMovementAnimationSpeedScale(0f);
    }

    /// <summary>Detaches from the climbable and starts the re-grab lockout.</summary>
    private void ReleaseClimb()
    {
        if (!isClimbing)
            return;

        isClimbing = false;
        curClimbable = null;
        lastClimbReleaseTime = Time.time;
        SetMovementAnimationSpeedScale(1f);
    }

    /// <summary>
    /// Moves along the climbable at ClimbSpeed by vertical input, until the center reaches its top. Jump hops
    /// off, horizontal input mounts onto a surface beside it when one is in reach, and climbing down onto
    /// ground or past the bottom lets go. Held in place while attacking.
    /// </summary>
    private void UpdateClimbMovement()
    {
        if (curClimbable == null)
        {
            ReleaseClimb();
            SetCurrentMoveState(MovementState.Null);
            return;
        }

        if (actionState.CurActionState == ActionState.Attacking)
        {
            rb.linearVelocity = Vector3.zero;
            SnapToClimbableX();
            SetMovementAnimationSpeedScale(0f);
            return;
        }

        if (climbJumpOffAllowed)
        {
            JumpOffClimbable();
            return;
        }

        if (climbMountAllowed && TryFindMountSurface(horizontalInfluence > 0 ? 1 : -1))
        {
            MountFromClimb();
            return;
        }

        Bounds bounds = sceneObject.Bounds;
        float climbSpeed = curMovementData.ClimbSpeed;
        float yVelocity = verticalInfluence * climbSpeed;

        bool groundReleased = actionState.CurGroundedState == GroundedState.Grounded &&
                              Time.time >= climbStartTime + climbGroundReleaseDelay;

        if (yVelocity < 0 && (groundReleased || bounds.min.y <= curClimbable.Bottom))
        {
            ReleaseClimb();
            SetCurrentMoveState(MovementState.Null);
            return;
        }

        if (yVelocity > 0)
        {
            float maxYVelocity = Mathf.Max(0f, (curClimbable.Top - bounds.center.y) / Time.fixedDeltaTime);
            yVelocity = Mathf.Min(yVelocity, maxYVelocity);
        }

        rb.linearVelocity = new Vector3(0f, yVelocity, 0f);
        SnapToClimbableX();
        SetMovementAnimationSpeedScale(yVelocity / climbSpeed);
    }

    /// <summary>Lets go with a hop toward the held horizontal input, or the facing direction when none is held.</summary>
    private void JumpOffClimbable()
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

    /// <summary>Lets go and ledge climbs onto the surface found by TryFindMountSurface.</summary>
    private void MountFromClimb()
    {
        ReleaseClimb();

        SetCurrentMoveState(MovementState.LedgeClimb);
        if (curMovementState == MovementState.LedgeClimb)
            BeginLedgeClimb();
    }

    private void SnapToClimbableX()
    {
        float xOffset = curClimbable.X - sceneObject.Bounds.center.x;
        if (Mathf.Abs(xOffset) > 0.0001f)
            transform.position += new Vector3(xOffset, 0f, 0f);
    }

    #endregion


    /// <summary>Scales the playback speed of the current movement clip. Negative plays it in reverse.</summary>
    private void SetMovementAnimationSpeedScale(float scale)
    {
        if (Mathf.Approximately(scale, movementAnimationSpeedScale))
            return;

        movementAnimationSpeedScale = scale;
        MovementAnimationSpeedScaleChangedEvent?.Invoke(scale);
    }
}
