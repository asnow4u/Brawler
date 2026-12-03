using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public partial class InputMovementHandler : MovementHandler, IMovementAction, IAttackCancel
{    
    private IMovementInput movementInput;
    private IInputBuffer inputBuffer;

    // Optional Components
    private IHitBoxHandler[] hitBoxHandlers;
    private IGuard guard;
    private IRespawnable respawnable;

    [Header("Movement State")]
    [SerializeField] private MovementState curMovementState;
    public MovementState CurMovementState => curMovementState;
    
    [Header("Influence")]
    private float horizontalInfluence => movementInput.HorizontalInfluence;
    private float verticalInfluence => movementInput.VerticalInfluence;
    private float jumpInfluence => movementInput.JumpInfluence;
    
    [Header("Ledge Climb")]
    [SerializeField] private float ledgeClimbDuration = 0.2f;
    private bool isLedgeClimbing = false;
    private float ledgeClimbStartTime = -100f;
    private Vector3 ledgeClimbStartPosition;
    private Vector3 ledgeClimbPullUpPosition;
    private Vector3 ledgeClimbStandPosition;
    private float storedLedgeClimbXVelocity;
    private const float requiredLedgeClimbPercentage = 0.3f;

    [Header("DI / Drift")]
    [Tooltip("Max degrees DI can rotate the launch angle during the hit pause. Magnitude is never changed.")]
    [Range(0f, 45f)]
    [SerializeField] protected float maxDIAngle = 15f;
    [Tooltip("Cap on total horizontal velocity mid-flight drift can add across one hitstun. Keeps drift a nudge, not a steer.")]
    [Range(0f, 10f)]
    [SerializeField] private float maxDriftSpeed = 2.5f;
    [Tooltip("How fast drift ramps toward maxDriftSpeed while a direction is held during Travel/Recovery.")]
    [Range(0f, 30f)]
    [SerializeField] private float driftAccel = 8f;
    private float driftVelocityApplied = 0f;    

    private float groundedAttackDecceleration = 0f;

    // Events
    public event Action<MovementState> MovementStateChangedEvent;    
    
    
    #region Movement Conditions

    private bool groundedMovementAllowed => curMovementData.GroundedMovementValid &&
                                            horizontalInfluence != 0 &&
                                            !isRunningIntoUnclimbableWall &&
                                            actionState.CurActionState <= ActionState.Moving;

    private bool isRunningIntoUnclimbableWall => ((horizontalInfluence > 0 && IsAgainstRightWall()) || (horizontalInfluence < 0 && IsAgainstLeftWall())) &&
                                                 !ledgeClimbAllowed;

    private bool aerialMovementAllowed => curMovementData.AerialMovementValid &&
                                          (horizontalInfluence != 0 || verticalInfluence != 0) &&
                                          actionState.CurActionState <= ActionState.Attacking;

    private bool ledgeClimbAllowed => curMovementData.LedgeClimbValid &&
                                      ((horizontalInfluence > 0 && IsAgainstRightLedge()) || (horizontalInfluence < 0 && IsAgainstLeftLedge())) &&
                                      actionState.CurActionState <= ActionState.Moving;

    private bool IsAttackPermittedMovementState(MovementState moveState) => moveState == MovementState.AirMove;

    private bool IsGuarding => guard != null && guard.CurGuardState != GuardState.Null;

    private bool IsCountering => guard != null && guard.CurGuardState == GuardState.Counter;

    #endregion
    

    #region Initialize / Destroy

    protected override void Awake()
    {
        movementInput = GetComponent<IMovementInput>();
        if (movementInput == null)
            Debug.LogError("InputMovementHandler Requires a IMovmentInput. If no input is desired use MovementHandler instead.", this);

        inputBuffer = GetComponent<IInputBuffer>();
        if (inputBuffer == null)
            Debug.LogError("InputMovementHandler Requires a IInputBuffer. If no input is desired use MovementHandler instead.", this);

        animationEventHandler = GetComponentInChildren<IAnimationEvent>();
        if (animationEventHandler == null)
            Debug.LogError("InputMovementHandler Requires a IAnimationEvent in its children to drive jumps.", this);

        // Optional Components
        hitBoxHandlers = GetComponents<IHitBoxHandler>();
        guard = GetComponent<IGuard>();
        respawnable = GetComponent<IRespawnable>();

        base.Awake();
    }

    protected override void RegisterToEvents()
    {        
        actionState.ActionStateChangedEvent += OnActionStateChanged;
        actionState.GroundedStateChangedEvent += OnGroundedStateChanged;
        hurtBoxHandler.OnHitEvent += OnHitByAttack;
        statHandler.AttackStatsChangedEvent += OnAttackStatsChanged;

        if (animationEventHandler != null)
            animationEventHandler.OnAnimationEventFiredEvent += OnJumpAnimationEvent;

        foreach (IHitBoxHandler hitBoxHandler in hitBoxHandlers)
            hitBoxHandler.OnHitConnected += OnHitConnected;

        if (respawnable != null)
            respawnable.RespawnedEvent += OnRespawned;

        base.RegisterToEvents();
    }

    protected override void UnregisterFromEvents()
    {
        actionState.ActionStateChangedEvent -= OnActionStateChanged;
        actionState.GroundedStateChangedEvent -= OnGroundedStateChanged;
        hurtBoxHandler.OnHitEvent -= OnHitByAttack;
        statHandler.AttackStatsChangedEvent -= OnAttackStatsChanged;

        if (animationEventHandler != null)
            animationEventHandler.OnAnimationEventFiredEvent -= OnJumpAnimationEvent;

        foreach (IHitBoxHandler hitBoxHandler in hitBoxHandlers)
            hitBoxHandler.OnHitConnected -= OnHitConnected;

        if (respawnable != null)
            respawnable.RespawnedEvent -= OnRespawned;
    
        base.UnregisterFromEvents();
    }

    private void OnActionStateChanged(ActionState state)
    {
        if ((state == ActionState.Attacking || state == ActionState.Guarding) && isDashing)
            EndDash();

        if (state > ActionState.Moving)
        {
            CancelJump();

            // NOTE: Attacking from a climbable stays on it.
            if (state != ActionState.Attacking)
                ReleaseClimb();
        }
    }

    private void OnGroundedStateChanged(GroundedState groundedState)
    {
        hasJumped = false;

        if (groundedState == GroundedState.Grounded)
        {
            airJumpsPerformed = 0;

            // NOTE: A pending jump squat continues through landing and launches from the ground.
            if (!isJumpSquatPending && !isClimbing)
            {
                EndJumpAnimation();
                StartWaveLanding();
            }
        }
        else if (groundedState == GroundedState.Airborn)
        {
            if (isDashing)
                EndDash();

            if (curMovementState == MovementState.GroundMove)
                lastGroundedTime = Time.time;
        }
    }

    private void OnAttackStatsChanged(AttackStatData attackStats)
    {
        groundedAttackDecceleration = attackStats.GroundedAttackDecceleration;
    }

    private void OnHitByAttack(KnockBackHitData hitData)
    {
        inputBuffer?.Clear(BufferedInput.Jump);
    }

    /// <summary>Ends any dash, jump, fast fall or ledge climb and returns the movement state to Null.</summary>
    private void OnRespawned()
    {
        EndDash();
        CancelJump();
        EndFastFall();
        ClearCancelWindow();
        ReleaseClimb();

        isLedgeClimbing = false;
        hasJumped = false;
        airJumpsPerformed = 0;
        driftVelocityApplied = 0f;

        SetCurrentMoveState(MovementState.Null);
    }

    private void OnHitConnected(HitSenderData hitSenderData)
    {        
        if (hitSenderData is not AttackHitSenderData attackSenderData)
            return;

        hitCancelExecuteTime = Time.time + attackSenderData.hitPauseTime;
    }

    #endregion


    #region Environment Collision Check

    private bool IsAgainstWall()
    {
        return IsAgainstRightWall() || IsAgainstLeftWall();
    }

    private bool IsAgainstRightWall()
    {
        return sceneObject.TryDetectCollision(Direction.Right, 0.5f, LayerMask.GetMask("Environment"), out _);
    }

    private bool IsAgainstLeftWall()
    {
        return sceneObject.TryDetectCollision(Direction.Left, 0.5f, LayerMask.GetMask("Environment"), out _);
    }

    private bool IsAgainstRightLedge()
    {
        if (sceneObject.TryDetectCollision(Direction.Right, 0.5f, LayerMask.GetMask("Ledge"), out Collider collider))
        {
            return CheckLedge(collider, 1);
        }
        return false;    
    } 

    private bool IsAgainstLeftLedge()
    {
        if (sceneObject.TryDetectCollision(Direction.Left, 0.5f, LayerMask.GetMask("Ledge"), out Collider collider))
        {
            return CheckLedge(collider, -1);
        }
        return false;
    }

    private bool CheckLedge(Collider collider, int dirX)
    {
        //Scene Object must be above the edge to vault
        if (sceneObject.Bounds.max.y <= collider.bounds.max.y) return false;

        //Calculate how much of the other collider is above this edge
        float heightDifference = sceneObject.Bounds.max.y - collider.bounds.max.y;
        float percentageAboveLedge = heightDifference / sceneObject.Bounds.size.y;  

        bool canClimb = percentageAboveLedge >= requiredLedgeClimbPercentage;

        if (canClimb)
            SetLedgeClimbPositions(collider.bounds.max.y, dirX);

        return canClimb;
    }

    /// <summary>Sets the start, pull up and stand positions of a ledge climb onto a ledge top in the given direction.</summary>
    private void SetLedgeClimbPositions(float ledgeTopY, int dirX)
    {
        ledgeClimbStartPosition = transform.position;

        // Center of the sceneObject lines up with the top of the collider
        float centerToPositionOffset = transform.position.y - sceneObject.Bounds.center.y;
        ledgeClimbStartPosition.y = ledgeTopY + centerToPositionOffset;

        ledgeClimbPullUpPosition = ledgeClimbStartPosition;
        ledgeClimbPullUpPosition.y = ledgeTopY + 0.05f;

        ledgeClimbStandPosition = ledgeClimbPullUpPosition;
        ledgeClimbStandPosition.x += dirX * (sceneObject.Bounds.extents.x + 0.5f);
        // Stand flush on the ledge top: the 0.05 clearance is only for the forward slide (it eases out over the
        // second half). Ending 0.05 up left the wolf airborne for a few frames (air idle) after the climb.
        ledgeClimbStandPosition.y = ledgeTopY;
    }

    #endregion


    #region State Updates

    private void SetCurrentMoveState(MovementState moveState)
    {        
        // NOTE: Jump states re-enter so a repeated jump restarts its animation.
        if (moveState == curMovementState && !IsJumpState(moveState))
            return;

        bool permittedDuringAttack = actionState.CurActionState == ActionState.Attacking && 
                                     IsAttackPermittedMovementState(moveState);

        if (moveState == MovementState.Null || permittedDuringAttack || actionState.TryChangeState(ActionState.Moving))
        {
            if (moveState == MovementState.Null && actionState.CurActionState == ActionState.Moving)
                actionState.ChangeState(ActionState.Idle);

            if (!IsJumpState(moveState))
                CancelJump();

            curMovementState = moveState;
            sceneObject.Log("Movement State: " + moveState.ToString());
            MovementStateChangedEvent?.Invoke(moveState);
        }
    }        

    private void UpdateGroundedMovementState()
    {
        if (isJumpMovementStateLocked || isLaunchRising || isLedgeClimbing) 
            return;

        if (IsGuarding)
        {
            SetCurrentMoveState(MovementState.Null);
            return;
        }

        // NOTE: Dash locked until it ends, a jump cancel, or a wall run.
        if (isDashing)
        {
            if (groundedJumpMovementAllowed)
            {
                EndDash();
                SetCurrentMoveState(MovementState.GroundJump);
                StartJump();
            }
            else if (wallRunAllowed)
            {
                EndDash();
                SetCurrentMoveState(MovementState.WallRun);
                if (curMovementState == MovementState.WallRun)
                    StartJump();
            }
        }

        //Jump
        else if (groundedJumpMovementAllowed)
        {
            SetCurrentMoveState(MovementState.GroundJump);
            StartJump();
        }

        //Climb
        else if (climbAllowed)
        {
            SetCurrentMoveState(MovementState.Climb);
            if (curMovementState == MovementState.Climb)
                BeginClimb(climbCandidate);
        }

        //Wall Run
        else if (wallRunAllowed)
        {
            SetCurrentMoveState(MovementState.WallRun);
            if (curMovementState == MovementState.WallRun)
                StartJump();
        }

        //Horizontal Movement
        else if (groundedMovementAllowed)
        {
            //Ledge Climb
            if (ledgeClimbAllowed)
            {
                SetCurrentMoveState(MovementState.LedgeClimb);
                if (curMovementState == MovementState.LedgeClimb)
                    BeginLedgeClimb();
            }

            // Dash initiation (standstill, walk -> dash, or pivot)
            else if (dashInitiationAllowed)
                StartInitialRunDash();

            else
                SetCurrentMoveState(MovementState.GroundMove);
        }

        //Idle
        else
            SetCurrentMoveState(MovementState.Null);
    }

    private void UpdateAerialMovementState()
    {
        if (isJumpMovementStateLocked || isLedgeClimbing)
            return;

        if (IsGuarding)
        {
            SetCurrentMoveState(MovementState.Null);
            return;
        }

        if (isDashing)
        {
            if (aerialJumpMovementAllowed)
            {
                SetCurrentMoveState(MovementState.AirJump);
                if (curMovementState == MovementState.AirJump)
                {
                    EndDash();
                    StartJump();
                }
            }
        }

        //Coyote Time Jump
        else if (coyoteJumpMovementAllowed)
        {
            SetCurrentMoveState(MovementState.GroundJump);
            if (curMovementState == MovementState.GroundJump)
                StartJump();
        }

        //Wall Jump
        else if (wallJumpAllowed)
        {
            SetCurrentMoveState(MovementState.WallJump);
            if (curMovementState == MovementState.WallJump)
                StartJump();
        }

        //Air Jump
        else if (aerialJumpMovementAllowed)
        {
            SetCurrentMoveState(MovementState.AirJump);
            if (curMovementState == MovementState.AirJump)
                StartJump();
        }

        //Climb
        else if (climbAllowed)
        {
            SetCurrentMoveState(MovementState.Climb);
            if (curMovementState == MovementState.Climb)
                BeginClimb(climbCandidate);
        }
        
        //Ledge Climb
        else if (ledgeClimbAllowed)
        {
            SetCurrentMoveState(MovementState.LedgeClimb);
            if (curMovementState == MovementState.LedgeClimb)
                BeginLedgeClimb();
        }

        //Jump animation holds the jump state
        else if (isJumpAnimationActive)
            return;
                       
        //Accelerate
        else if (aerialMovementAllowed)
            SetCurrentMoveState(MovementState.AirMove);

        //Idle
        else
            SetCurrentMoveState(MovementState.Null);
    }   

    #endregion


    #region Gravity

    protected override bool UsesNativeGravity => false;

    protected override float MaxFallSpeed => isFastFalling ? curMovementData.FastFallVelocity : base.MaxFallSpeed;

    protected override void ApplyGravity()
    {
        if (isLedgeClimbing || isDashing || IsCountering || isClimbing)
            return;

        base.ApplyGravity();        
    }

    protected override float CalculateGravityForce()
    {
        float gravityForce = base.CalculateGravityForce();

        if (IsGuarding && actionState.CurGroundedState == GroundedState.Airborn)
            gravityForce *= guard.AirGravityScale;

        return gravityForce;
    }

    #endregion


    protected override void UpdateMovement()
    {
        if (isClimbing)
        {
            UpdateClimbMovement();
            UpdateJump();
            UpdateBuffer();
            return;
        }

        UpdateFastFall();

        base.UpdateMovement(); 
        
        UpdateJump();
        UpdateBuffer();
    }    


    #region Ground Movement

    protected override void UpdateGroundedMovement()
    {
        UpdateGroundedMovementState();

        switch (curMovementState)
        {
            case MovementState.Null:
                if (IsGuarding)
                    UpdateGuardWalk();
                else if (actionState.CurActionState == ActionState.Attacking)
                    DeccelerateGroundedAttackSlide();
                else
                    DeccelerateGroundedMovement();
                break;

            case MovementState.LedgeClimb:
                UpdateLedgeClimbMovement();
                break;

            case MovementState.Dash:
                UpdateDash();
                break;

            case MovementState.GroundMove:
                UpdateGroundedAcceleration();
                break;

            case MovementState.GroundJump:
                UpdateGroundedAcceleration();
                break;

            case MovementState.WallRun:
                break;
        }
    }    

    private void UpdateGroundedAcceleration()
    {
        float currentX = rb.linearVelocity.x;

        // 1. Kill momentum if reversing
        if (horizontalInfluence != 0 && Mathf.Sign(horizontalInfluence) != Mathf.Sign(currentX))
        {
            currentX = 0;
        }

        // 2. Apply acceleration
        currentX += horizontalInfluence * curMovementData.GroundedAcceleration * Time.fixedDeltaTime;

        // 3. Clamp
        float maxSpeed = curMovementData.MaxGroundedVelocity;
        currentX = Mathf.Clamp(currentX, -maxSpeed, maxSpeed);

        rb.linearVelocity = new Vector3(currentX, rb.linearVelocity.y, 0);

        if (horizontalInfluence != 0 &&
            (sceneObject.IsFacingRightDirection && rb.linearVelocity.x < 0 ||
             !sceneObject.IsFacingRightDirection && rb.linearVelocity.x > 0))
        {
            sceneObject.TurnAround();
        }
    }

    /// <summary>Decelerates while guarding. Input only turns the object, during Hold. Held in place during the counter.</summary>
    private void UpdateGuardWalk()
    {
        if (IsCountering)
        {
            rb.linearVelocity = Vector3.zero;
            return;
        }

        DeccelerateGroundedMovement();
        TurnTowardGuardInput();
    }

    /// <summary>Horizontal speed, rising, and falling past the air guard fall speed slow down at the air slowdown rate. Input only turns the object, during Hold. Held in place during the counter.</summary>
    private void UpdateGuardAirMovement()
    {
        if (IsCountering)
        {
            rb.linearVelocity = Vector3.zero;
            return;
        }

        float slowdown = guard.AirSlowdownRate * Time.fixedDeltaTime;
        float maxFallSpeed = guard.AirMaxFallSpeed;

        Vector3 velocity = rb.linearVelocity;

        velocity.x = Mathf.MoveTowards(velocity.x, 0f, slowdown);

        if (velocity.y > 0f)
            velocity.y = Mathf.MoveTowards(velocity.y, 0f, slowdown);
        else if (velocity.y < -maxFallSpeed)
            velocity.y = Mathf.MoveTowards(velocity.y, -maxFallSpeed, slowdown);

        velocity.z = 0f;
        rb.linearVelocity = velocity;

        TurnTowardGuardInput();
    }

    /// <summary>Turns to face the held horizontal input during Hold.</summary>
    private void TurnTowardGuardInput()
    {
        if (guard.CurGuardState != GuardState.Hold)
            return;

        if (horizontalInfluence > 0 && !sceneObject.IsFacingRightDirection ||
            horizontalInfluence < 0 && sceneObject.IsFacingRightDirection)
        {
            sceneObject.TurnAround();
        }
    }

    private void DeccelerateGroundedAttackSlide()
    {
        float decceleration = groundedAttackDecceleration;

        if (decceleration == 0)
        {            
            decceleration = curMovementData.GroundedDecceleration;
            Debug.LogWarning("Attack Decceleration not set", gameObject);
        }

        if (rb.linearVelocity.x > 0)
        {
            float v = rb.linearVelocity.x - decceleration * Time.fixedDeltaTime;
            if (v < 0) v = 0;
            rb.linearVelocity = new Vector3(v, rb.linearVelocity.y, 0);
        }
        else if (rb.linearVelocity.x < 0)
        {
            float v = rb.linearVelocity.x + decceleration * Time.fixedDeltaTime;
            if (v > 0) v = 0;
            rb.linearVelocity = new Vector3(v, rb.linearVelocity.y, 0);
        }
    }

    #endregion


    #region Aerial Movement

    protected override void UpdateAerialMovement()
    {        
        UpdateAerialMovementState();

        switch (curMovementState)
        {
            case MovementState.Dash:
                UpdateDash();
                break;

            case MovementState.LedgeClimb:
                UpdateLedgeClimbMovement();
                break;

            case MovementState.Null:
                if (IsGuarding)
                    UpdateGuardAirMovement();
                else
                {
                    DeccelerateAerialXMovement();
                    DeccelerateAerialYRisingMovement();
                }
                break;

            case MovementState.AirMove:

                //Horizontal Movement
                if (horizontalInfluence != 0)
                    AccelerateAerialXMovement();
                else
                    DeccelerateAerialXMovement();

                //Vertical pullback only when above rising max; fast-fall handled by gravity
                DeccelerateAerialYRisingMovement();
                break;

            case MovementState.GroundJump:
            case MovementState.AirJump:
            case MovementState.WallJump:
            case MovementState.WallRun:

                //Horizontal Movement
                if (horizontalInfluence != 0)
                    AccelerateAerialXMovement();
                else
                    DeccelerateAerialXMovement();
                break;
        }
    }

    private void AccelerateAerialXMovement()
    {
        float maxXVelocity = curMovementData.MaxAerialXVelocity;
        float acceleration = curMovementData.AerialXAcceleration;

        //Positive Acceleration
        if (horizontalInfluence > 0)
        {
            float acceleratedXValue = rb.linearVelocity.x + (acceleration * Time.fixedDeltaTime);

            if (acceleratedXValue > maxXVelocity)
                acceleratedXValue = maxXVelocity;

            rb.linearVelocity = new Vector3(acceleratedXValue, rb.linearVelocity.y, 0);
        }

        //Negative Acceleration
        else if (horizontalInfluence < 0)
        {
            float acceleratedXValue = rb.linearVelocity.x - (acceleration * Time.fixedDeltaTime);

            if (acceleratedXValue < -maxXVelocity)
                acceleratedXValue = -maxXVelocity;

            rb.linearVelocity = new Vector3(acceleratedXValue, rb.linearVelocity.y, 0);
        }
    }


    #endregion


    #region  HitStun

    protected override void OnRecievedHitStunKnockback(KnockBackHitData hitData)
    {        
        inputBuffer?.ClearAll();
        driftVelocityApplied = 0f;
        EndFastFall();
        ClearCancelWindow();
        ReleaseClimb();

        if (curMovementState == MovementState.Climb)
            SetCurrentMoveState(MovementState.Null);

        base.OnRecievedHitStunKnockback(hitData);
    }

    protected override void UpdateHitStunMovement()
    {
        isJumpSquatPending = false;
        base.UpdateHitStunMovement();
    }


    // Direction Launch Influence
    protected override Vector3 ApplyLaunchVelocity(Vector3 knockbackVelocity)
    {
        if (maxDIAngle <= 0f)
            return knockbackVelocity; 

        float magnitude = knockbackVelocity.magnitude;
        if (magnitude < 0.0001f)
            return knockbackVelocity;

        Vector2 knockDir = new Vector2(knockbackVelocity.x, knockbackVelocity.y) / magnitude;
        Vector2 input = new Vector2(horizontalInfluence, verticalInfluence);

        // Component of input perpendicular to the knockback direction.
        Vector2 perp = input - Vector2.Dot(input, knockDir) * knockDir;
        float perpAmount = Mathf.Clamp01(perp.magnitude);
        if (perpAmount < 0.0001f)
            return knockbackVelocity;

        Vector2 perpDir = perp / perp.magnitude;

        // Blend the original direction toward the perpendicular by the DI angle, then restore magnitude.
        float angleRad = maxDIAngle * Mathf.Deg2Rad * perpAmount;
        Vector2 newDir = knockDir * Mathf.Cos(angleRad) + perpDir * Mathf.Sin(angleRad);

        return new Vector3(newDir.x, newDir.y, 0f) * magnitude;
    }

    // Mid-flight drift (DI): additive, accumulator-capped horizontal nudge while a direction is held.
    protected override void ApplyHitStunDrift()
    {
        if (maxDriftSpeed <= 0f || horizontalInfluence == 0f)
            return;

        float delta = driftAccel * horizontalInfluence * Time.fixedDeltaTime;
        float newApplied = Mathf.Clamp(driftVelocityApplied + delta, -maxDriftSpeed, maxDriftSpeed);
        float actualDelta = newApplied - driftVelocityApplied;
        driftVelocityApplied = newApplied;

        if (actualDelta != 0f)
        {
            Vector3 v = rb.linearVelocity;
            v.x += actualDelta;
            rb.linearVelocity = v;
        }
    }

    #endregion


    #region Ledge Climb

    private void BeginLedgeClimb()
    {
        isLedgeClimbing = true;
        ledgeClimbStartTime = Time.time;
        storedLedgeClimbXVelocity = rb.linearVelocity.x;
        rb.linearVelocity = Vector3.zero;
        rb.useGravity = false;
        
        transform.position = ledgeClimbStartPosition;

        // Ensure player is facing the ledge
        if (horizontalInfluence > 0 && !sceneObject.IsFacingRightDirection)
            sceneObject.TurnAround();
        else if (horizontalInfluence < 0 && sceneObject.IsFacingRightDirection)
            sceneObject.TurnAround();
    }

    private void UpdateLedgeClimbMovement()
    {
        float elapsed = Time.time - ledgeClimbStartTime;

        if (elapsed >= ledgeClimbDuration)
        {
            transform.position = ledgeClimbStandPosition;
            rb.linearVelocity = new Vector3(storedLedgeClimbXVelocity, 0, 0);
            isLedgeClimbing = false;
            // Hand straight to the grounded state (no idle / air idle in between): run on if input is held.
            SetCurrentMoveState(groundedMovementAllowed ? MovementState.GroundMove : MovementState.Null);
            return;
        }

            float t = Mathf.Clamp01(elapsed / ledgeClimbDuration);
            float easedT = Mathf.SmoothStep(0f, 1f, t);

            if (easedT < 0.5f)
            {
                float phaseT = easedT * 2f;
            transform.position = Vector3.Lerp(ledgeClimbStartPosition, ledgeClimbPullUpPosition, phaseT);
            }
            else
            {
                float phaseT = (easedT - 0.5f) * 2f;
            transform.position = Vector3.Lerp(ledgeClimbPullUpPosition, ledgeClimbStandPosition, phaseT);
            }
    }

    #endregion
}