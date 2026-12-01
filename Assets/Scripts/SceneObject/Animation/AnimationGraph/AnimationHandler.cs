using System;
using UnityEngine;


/*NOTE: 
*   The playable api bypasses the animator controller when playing animations
    Methods like animator.GetCurrentAnimatorClipInfo() will not work while using the playable api
*/

[RequireComponent(typeof(ActionStateHandler))]
[RequireComponent(typeof(StatHandler))]
[RequireComponent(typeof(HurtBoxHandler))]
public class AnimationHandler : MonoBehaviour, IAnimation
{
    //Dependencies
    IActionState actionState;
    IStats statHandler;
    ISOHurtBoxHandler hurtBoxHandler;

    IMovementAction movementHandler;
    IAttack attackHandler;
    IGuard guardHandler;
    IHitBoxHandler[] hitBoxHandlers;
    IRootMotion rootMotionReceiver;

    private Animator animator;

    private AnimationGraph animationGraph;

    private ISceneObject sceneObject;
    private Transform model;
    private Vector3 modelRestPosition;
    private Quaternion modelRestRotation;
    private bool rotatesOnHitStun;
    private float hitStunAngle;
    private float recoveryStartAngle;
    private float recoveryElapsed;
    private bool isEasingUpright;

    private AnimationStatData.AnimationData groundGuardAnimation;
    private AnimationStatData.AnimationData airGuardAnimation;
    private bool isAirGuardApplied;

    [Tooltip("Applies the root motion of the playing clips to this SceneObject. Each clip's import settings decide which axes carry root motion.")]
    [SerializeField] private bool useRootMotion = false;

    [SerializeField] RuntimeAnimatorController idleController;
    [SerializeField] RuntimeAnimatorController movementController;
    [SerializeField] RuntimeAnimatorController guardController;
    [SerializeField] RuntimeAnimatorController attackController;
    [SerializeField] RuntimeAnimatorController staggerController;
    [SerializeField] RuntimeAnimatorController hitStunController;

    #region Getters

    public float GetCurrentAnimationDelta()
    {
        var stateInfo = animator.GetCurrentAnimatorStateInfo(0);
        return stateInfo.normalizedTime % 1f;
    }

    #endregion


    #region Initialize / Destroy

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator == null)
            Debug.LogError("AnimationHandler Animator is null", gameObject);        
        animator.runtimeAnimatorController = null; //Ensure animator controller is null to avoid conflicts with playable graph
        animator.applyRootMotion = useRootMotion;

        sceneObject = GetComponent<ISceneObject>();
        model = animator.transform;
        modelRestPosition = model.localPosition;
        modelRestRotation = model.localRotation;
        rotatesOnHitStun = sceneObject.ObjectType == SceneObjectType.Player || sceneObject.ObjectType == SceneObjectType.Enemy;

        // eventHandler = animator.GetComponentInChildren<AnimationEventHandler>();
        // if (eventHandler == null)
        //     Debug.LogError("AnimationHandler AnimatorEventHandler is null", gameObject);

        if (idleController == null || hitStunController == null)
            Debug.LogError("AnimationHandler IdleController and/or HitStunController are null", gameObject);

        actionState = GetComponent<IActionState>();
        statHandler = GetComponent<IStats>();
        hurtBoxHandler = GetComponent<ISOHurtBoxHandler>();
        movementHandler = GetComponent<IMovementAction>();
        attackHandler = GetComponent<IAttack>();
        guardHandler = GetComponent<IGuard>();
        hitBoxHandlers = GetComponents<IHitBoxHandler>();
        rootMotionReceiver = GetComponent<IRootMotion>();
        animationGraph = new AnimationGraph(animator, idleController, movementController, guardController, attackController, staggerController, hitStunController);
        
        RegisterToEvents();
    }

    private void Start()
    {
        if (guardHandler == null)
            return;

        if (guardHandler.GroundGuardAnimation != null)
            groundGuardAnimation = new AnimationStatData.AnimationData(guardHandler.GroundGuardAnimation, guardHandler.GroundGuardAnimationSpeed);

        if (guardHandler.AirGuardAnimation != null)
            airGuardAnimation = new AnimationStatData.AnimationData(guardHandler.AirGuardAnimation, guardHandler.AirGuardAnimationSpeed);

        isAirGuardApplied = actionState.CurGroundedState == GroundedState.Airborn;
        animationGraph.SetGuardAnimation(GetGuardAnimation(isAirGuardApplied));
    }

    /// <summary>Returns the air guard clip when airborne, otherwise the ground guard clip. The air clip falls back to the ground clip when empty.</summary>
    private AnimationStatData.AnimationData GetGuardAnimation(bool airborne)
    {
        if (airborne && airGuardAnimation != null)
            return airGuardAnimation;

        return groundGuardAnimation;
    }

    /// <summary>Swaps the guard clip to match the grounded state. Restarts the current guard state on the new clip while guarding.</summary>
    private void OnGroundedStateChanged(GroundedState groundedState)
    {
        if (guardHandler == null)
            return;

        bool airborne = groundedState == GroundedState.Airborn;
        if (airborne == isAirGuardApplied)
            return;

        isAirGuardApplied = airborne;
        animationGraph.SetGuardAnimation(GetGuardAnimation(airborne));

        if (guardHandler.CurGuardState != GuardState.Null)
            animationGraph.ChangeGuardStateInput(guardHandler.CurGuardState);
    }

    public void RegisterToEvents()
    {
        statHandler.AnimationStatsChangedEvent += OnAnimationStatsChanged;

        actionState.ActionStateChangedEvent += OnActionStateChanged;
        actionState.IdleStateChangedEvent += OnIdleStateChanged;
        actionState.GroundedStateChangedEvent += OnGroundedStateChanged;
        hurtBoxHandler.OnHitEvent += OnHitReceived;
        hurtBoxHandler.LaunchRedirectedEvent += OnLaunchRedirected;
        hurtBoxHandler.HitStunStateChangedEvent += OnHitStunStateChanged;
        hurtBoxHandler.StaggerStateChangedEvent += OnStaggerStateChanged;

        if (movementHandler != null)
        {
            movementHandler.MovementStateChangedEvent += OnMovementStateChanged;
            movementHandler.MovementAnimationSpeedScaleChangedEvent += OnMovementAnimationSpeedScaleChanged;
        }
        
        if (attackHandler != null)
            attackHandler.AttackStateChangedEvent += OnAttackStateChanged;

        if (guardHandler != null)
            guardHandler.GuardStateChangedEvent += OnGuardStateChanged;

        if (hitBoxHandlers != null)
        {
            foreach (IHitBoxHandler hitBoxHandler in hitBoxHandlers)
                hitBoxHandler.OnHitConnected += OnHitConnected;
        }
    }

    private void OnDestroy()
    {
        UnregisterToEvents();

        animationGraph.Dispose();
    }

    private void UnregisterToEvents()
    {
        statHandler.AnimationStatsChangedEvent -= OnAnimationStatsChanged;
        
        actionState.ActionStateChangedEvent -= OnActionStateChanged;
        actionState.IdleStateChangedEvent -= OnIdleStateChanged;
        actionState.GroundedStateChangedEvent -= OnGroundedStateChanged;
        
        
        hurtBoxHandler.OnHitEvent -= OnHitReceived;
        hurtBoxHandler.LaunchRedirectedEvent -= OnLaunchRedirected;
        hurtBoxHandler.HitStunStateChangedEvent -= OnHitStunStateChanged;
        hurtBoxHandler.StaggerStateChangedEvent -= OnStaggerStateChanged;

        if (movementHandler != null)
        {
            movementHandler.MovementStateChangedEvent -= OnMovementStateChanged;
            movementHandler.MovementAnimationSpeedScaleChangedEvent -= OnMovementAnimationSpeedScaleChanged;
        }

        if (attackHandler != null)
            attackHandler.AttackStateChangedEvent -= OnAttackStateChanged;

        if (guardHandler != null)
            guardHandler.GuardStateChangedEvent -= OnGuardStateChanged;

        if (hitBoxHandlers != null)
        {
            foreach (IHitBoxHandler hitBoxHandler in hitBoxHandlers)
                hitBoxHandler.OnHitConnected -= OnHitConnected;
        }
    }

    private void OnAnimationStatsChanged(AnimationStatData data)
    {
        animationGraph.SetIdleAnimations(data.GroundedIdleAnimation, data.AirIdleAnimation);
        animationGraph.SetMovementAnimations(data.MovementAnimations);
        animationGraph.SetAttackAnimations(data.AttackAnimations);
        animationGraph.SetHitStunAnimations(data.HitStunAnimation);
        animationGraph.SetStaggerAnimation(data.StaggerAnimation);
    }


    private void OnActionStateChanged(ActionState actionState)
    {
        animationGraph.OnActionStateChanged(actionState);
        rootMotionReceiver?.SetRootMotion(Vector3.zero, false);
    }

    /// <summary>Converts the model's root motion offset from the last evaluation into a world velocity, forwards it, then returns the model to its rest position and current hitstun rotation. Reports zero while blending between action states.</summary>
    private void ForwardRootMotion(float deltaTime)
    {
        if (!useRootMotion)
            return;

        Vector3 offset = model.parent.TransformVector(model.localPosition - modelRestPosition);
        Vector3 velocity = Vector3.zero;

        if (deltaTime > 0f && !animationGraph.IsBlending)
            velocity = offset / deltaTime;

        model.localPosition = modelRestPosition;
        model.localRotation = Quaternion.Euler(0f, 0f, hitStunAngle) * modelRestRotation;

        rootMotionReceiver?.SetRootMotion(velocity, animationGraph.IsPaused);
    }

    private void OnIdleStateChanged(IdleState idleState)
    {
        if (idleState == IdleState.Null)
            return;

        animationGraph.ChangeIdleStateInput(idleState);
    }

    private void OnMovementStateChanged(MovementState moveState)
    {
        if (moveState == MovementState.Null)
            return;

        animationGraph.ChangeMovementStateInput(moveState);        
    }

    private void OnMovementAnimationSpeedScaleChanged(float scale)
    {
        animationGraph.SetMovementSpeedScale(scale);
    }

    private void OnAttackStateChanged(AttackState attackState)
    {
        if (attackState == AttackState.Null)
            return;

        animationGraph.ChangeAttackStateInput(attackState);
    }

    private void OnHitStunStateChanged(HitStunState hitStunState)
    {
        if (rotatesOnHitStun)
            UpdateHitStunRotationState(hitStunState);

        if (hitStunState == HitStunState.Null)
            return;

        animationGraph.ChangeHitStunStateInput(hitStunState);
    }

    /// <summary>Starts the guard clip on Raise. Later guard states keep it playing.</summary>
    private void OnGuardStateChanged(GuardState guardState)
    {
        if (guardState != GuardState.Raise)
            return;

        animationGraph.ChangeGuardStateInput(guardState);
    }

    private void OnStaggerStateChanged(StaggerState staggerState)
    {
        if (staggerState == StaggerState.Null)
            return;

        animationGraph.ChangeStaggerStateInput(staggerState);
    }

    private void OnHitConnected(HitSenderData hitBoxConnectedData)
    {
        animationGraph.Pause(hitBoxConnectedData.hitPauseTime);
    }

    #endregion


    #region Hit Stun Rotation

    /// <summary>Rotates the model about its Z axis so its back (model up) faces the launch direction.</summary>
    private void OnHitReceived(KnockBackHitData hitData)
    {
        if (!rotatesOnHitStun)
            return;

        isEasingUpright = false;
        SetHitStunAngle(CalculateHitStunAngle(hitData.KnockBackVelocity));
    }

    /// <summary>Rotates the model to the redirected launch direction. During recovery the ease continues from the new angle.</summary>
    private void OnLaunchRedirected(Vector3 launchVelocity)
    {
        if (!rotatesOnHitStun)
            return;

        float angle = CalculateHitStunAngle(launchVelocity);

        if (isEasingUpright)
            recoveryStartAngle = angle;

        SetHitStunAngle(angle);
    }

    /// <summary>Returns the model Z angle that points the model's up along the launch, in facing-local space.</summary>
    private float CalculateHitStunAngle(Vector3 launchVelocity)
    {
        return Mathf.Atan2(Mathf.Abs(launchVelocity.x), launchVelocity.y) * Mathf.Rad2Deg;
    }

    private void UpdateHitStunRotationState(HitStunState hitStunState)
    {
        if (hitStunState == HitStunState.Recovery)
        {
            recoveryStartAngle = hitStunAngle;
            recoveryElapsed = 0f;
            isEasingUpright = true;
        }
        else if (hitStunState == HitStunState.Null)
        {
            isEasingUpright = false;
            SetHitStunAngle(0f);
        }
    }

    /// <summary>Eases the model's hitstun tilt back to upright over the recovery duration.</summary>
    private void EaseUpright(float deltaTime)
    {
        recoveryElapsed += deltaTime;

        float duration = hurtBoxHandler.RecoveryDuration;
        float t = duration > 0f ? Mathf.Clamp01(recoveryElapsed / duration) : 1f;

        SetHitStunAngle(Mathf.SmoothStep(recoveryStartAngle, 0f, t));

        if (t >= 1f)
            isEasingUpright = false;
    }

    private void SetHitStunAngle(float angle)
    {
        hitStunAngle = angle;
        model.localRotation = Quaternion.Euler(0f, 0f, angle) * modelRestRotation;
    }

    #endregion


    private void Update()
    {
        float deltaTime = Time.deltaTime;

        animationGraph.Update();
        animationGraph.Evaluate(deltaTime);
        ForwardRootMotion(deltaTime);

        if (isEasingUpright)
            EaseUpright(deltaTime);
    }
}
