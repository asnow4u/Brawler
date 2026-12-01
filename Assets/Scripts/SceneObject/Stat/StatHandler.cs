using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(ISceneObject))]
[RequireComponent(typeof(ActionStateHandler))]
[RequireComponent(typeof(Rigidbody))]
public class StatHandler : MonoBehaviour, IStats
{
    //Dependecies
    private ISceneObject sceneObject;
    private IActionState actionState;

    [SerializeField] private SceneObjectData baseSceneObjectData;

    private Rigidbody rb;

    //Events
    public event Action<AnimationStatData> AnimationStatsChangedEvent;
    public event Action<MovementStatData> MovementStatsChangedEvent;
    public event Action<AttackStatData> AttackStatsChangedEvent;
    public event Action<EnhancementStatData> EnhancementStatsChangedEvent;

    #region Initialize

    private void Awake()
    {
        if (baseSceneObjectData == null)
            Debug.LogError("StatHandler: No SceneObject Base Data found", gameObject);
        if (!baseSceneObjectData.IsValid())
            Debug.LogError("StatHandler: SceneObject Base Data is not valid", gameObject);

        sceneObject = GetComponent<ISceneObject>();
        if (sceneObject == null)
            Debug.LogError("StatHandler: No ISceneObject component found", gameObject);

        actionState = GetComponent<IActionState>();
        rb = GetComponent<Rigidbody>();
        UpdateAccumulatedMass(0f);

        RegisterToEvents();
    }

    private void RegisterToEvents()
    {
        SubscribeToRuntimeDataChanges();        
    }

    private void Start()
    {
        SetSceneObjectBaseStats();
    }

    private void OnDestroy()
    {
        UnregisterFromEvents();
    }

    private void UnregisterFromEvents()
    {        
        UnsubscribeFromRuntimeDataChanges();
    }

    #endregion


    #region Data

    private void SetSceneObjectBaseStats()
    {
        UpdateAnimationStats(baseSceneObjectData.MovementCollection);
        UpdateMovementStats(baseSceneObjectData.MovementCollection);        
    }

    public void UpdateAccumulatedMass(float extraMass)
    {
        if (rb != null)
            rb.mass = baseSceneObjectData.Mass + extraMass;
    }

    public void UpdateWeaponAnimationStats(AttackDataCollection attackData)
    {
        UpdateAnimationStats(null, attackData);
    }

    private void UpdateAnimationStats(MovementDataCollection movementData = null, AttackDataCollection attackData = null)
    {
        AnimationStatData statData = ParseAnimationData(movementData, attackData);
        if (statData != null)
            AnimationStatsChangedEvent?.Invoke(statData);
    }

    private void UpdateMovementStats(MovementDataCollection moveData)
    {
        MovementStatData statData = ParseMovementData(moveData);
        if (statData != null)
            MovementStatsChangedEvent?.Invoke(statData);
    }

    public void UpdateAttackStats(AttackStatData attackStats)
    {
        if (attackStats != null)
            AttackStatsChangedEvent?.Invoke(attackStats);
    }

    public void UpdateEnhancementStats(EnhancementStatData enhancementStats)
    {
        if (enhancementStats != null)
            EnhancementStatsChangedEvent?.Invoke(enhancementStats);
    }

    private AnimationStatData ParseAnimationData(MovementDataCollection movementData = null, AttackDataCollection attackData = null)
    {
        AnimationStatData statData = new AnimationStatData();

        AnimationData groundIdleAnimation = baseSceneObjectData.AnimationCollection.GroundIdleAnimation;
        statData.GroundedIdleAnimation = new AnimationStatData.AnimationData(groundIdleAnimation.Animation, groundIdleAnimation.AnimationSpeed);

        AnimationData airIdleAnimation = baseSceneObjectData.AnimationCollection.AirIdleAnimation;
        statData.AirIdleAnimation = new AnimationStatData.AnimationData(airIdleAnimation.Animation, airIdleAnimation.AnimationSpeed);

        AnimationData hitStunAnimation = baseSceneObjectData.AnimationCollection.HitStunAnimation;
        statData.HitStunAnimation = new AnimationStatData.AnimationData(hitStunAnimation.Animation, hitStunAnimation.AnimationSpeed);

        AnimationData staggerAnimation = baseSceneObjectData.AnimationCollection.StaggerAnimation;
        if (staggerAnimation != null)
            statData.StaggerAnimation = new AnimationStatData.AnimationData(staggerAnimation.Animation, staggerAnimation.AnimationSpeed);

        if (movementData != null)
        {
            //NOTE: Order needs to match that of the ActionState.MovementState enum

            Dictionary<int, AnimationStatData.AnimationData> movementAnimations = new Dictionary<int, AnimationStatData.AnimationData>();

            if (movementData.MoveData != null)
                movementAnimations.Add(0, new AnimationStatData.AnimationData(movementData.MoveData.AnimationData.Animation, movementData.MoveData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(0, null);            

            if (movementData.AirMoveData != null)
                movementAnimations.Add(1, new AnimationStatData.AnimationData(movementData.AirMoveData.AnimationData.Animation, movementData.AirMoveData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(1, null);            

            if (movementData.LedgeClimbData != null)
                movementAnimations.Add(5, new AnimationStatData.AnimationData(movementData.LedgeClimbData.AnimationData.Animation, movementData.LedgeClimbData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(5, null);

            if (movementData.GroundedJumpData != null)
                movementAnimations.Add(6, new AnimationStatData.AnimationData(movementData.GroundedJumpData.AnimationData.Animation, movementData.GroundedJumpData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(6, null);

            if (movementData.AirJumpData != null)
                movementAnimations.Add(7, new AnimationStatData.AnimationData(movementData.AirJumpData.AnimationData.Animation, movementData.AirJumpData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(7, null);

            if (movementData.WallJumpData != null)
                movementAnimations.Add(8, new AnimationStatData.AnimationData(movementData.WallJumpData.AnimationData.Animation, movementData.WallJumpData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(8, null);

            if (movementData.WallRunData != null)
                movementAnimations.Add(9, new AnimationStatData.AnimationData(movementData.WallRunData.AnimationData.Animation, movementData.WallRunData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(9, null);

            if (movementData.DashData != null)
                movementAnimations.Add(10, new AnimationStatData.AnimationData(movementData.DashData.AnimationData.Animation, movementData.DashData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(10, null);

            if (movementData.ClimbData != null)
                movementAnimations.Add(11, new AnimationStatData.AnimationData(movementData.ClimbData.AnimationData.Animation, movementData.ClimbData.AnimationData.AnimationSpeed));
            else
                movementAnimations.Add(11, null);

            statData.MovementAnimations = movementAnimations;
        }

        if (attackData != null)
        {
            //NOTE: Order needs to match that of the ActionState.AttackState enum

            Dictionary<int, AnimationStatData.AnimationData> attackAnimations = new Dictionary<int, AnimationStatData.AnimationData>();

            if (attackData.UpTiltData != null)
                attackAnimations.Add(0, new AnimationStatData.AnimationData(attackData.UpTiltData.AnimationData.Animation, attackData.UpTiltData.AnimationData.AnimationSpeed));
            else
                attackAnimations.Add(0, null);

            if (attackData.DownTiltData != null)
                attackAnimations.Add(1, new AnimationStatData.AnimationData(attackData.DownTiltData.AnimationData.Animation, attackData.DownTiltData.AnimationData.AnimationSpeed));
            else
                attackAnimations.Add(1, null);

            if (attackData.ForwardTiltData != null)
                attackAnimations.Add(2, new AnimationStatData.AnimationData(attackData.ForwardTiltData.AnimationData.Animation, attackData.ForwardTiltData.AnimationData.AnimationSpeed));
            else
                attackAnimations.Add(2, null);

            if (attackData.UpAirData != null)
                attackAnimations.Add(3, new AnimationStatData.AnimationData(attackData.UpAirData.AnimationData.Animation, attackData.UpAirData.AnimationData.AnimationSpeed));
            else
                attackAnimations.Add(3, null);

            if (attackData.DownAirData != null)
                attackAnimations.Add(4, new AnimationStatData.AnimationData(attackData.DownAirData.AnimationData.Animation, attackData.DownAirData.AnimationData.AnimationSpeed));
            else
                attackAnimations.Add(4, null);

            if (attackData.ForwardAirData != null)
                attackAnimations.Add(5, new AnimationStatData.AnimationData(attackData.ForwardAirData.AnimationData.Animation, attackData.ForwardAirData.AnimationData.AnimationSpeed));
            else
                attackAnimations.Add(5, null);

            statData.AttackAnimations = attackAnimations;
        }

        return statData;
    }   

    private MovementStatData ParseMovementData(MovementDataCollection data)
    {        
        MovementStatData statData = new MovementStatData();

        statData.MaxGroundedVelocity = baseSceneObjectData.GroundedMaxVelocity;
        statData.GroundedDecceleration = baseSceneObjectData.GroundedDecceleration;

        statData.MaxAerialXVelocity = baseSceneObjectData.AerialMaxXVelocity;
        statData.AerialXDecceleration = baseSceneObjectData.AerialXDecceleration;
        statData.MaxAerialRisingVelocity = baseSceneObjectData.AerialMaxRisingVelocity;
        statData.AerialRisingDecceleration = baseSceneObjectData.AerialRisingDecceleration;
        statData.MaxFallVelocity = baseSceneObjectData.AerialMaxFallVelocity;
    
        statData.GravityRaising = baseSceneObjectData.GravityRaising;
        statData.GravityFalling = baseSceneObjectData.GravityFalling;
        statData.GravityHitStunTravel = baseSceneObjectData.GravityHitStunTravel;
        statData.GravityHitStunRecovery = baseSceneObjectData.GravityHitStunRecovery;

        if (data == null)
            return statData;

        if (data.MoveData != null && data.MoveData.IsValid())
        {
            statData.GroundedAcceleration = data.MoveData.GroundedXAcceleration;
            statData.GroundedMovementValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.MoveData is null or invalid", gameObject);

        if (data.DashData != null && data.DashData.IsValid())
        {
            statData.WaveLandDashVelocity = data.DashData.WaveLandVelocity;
            statData.WaveLandDashDuration = data.DashData.WaveLandDuration;
            statData.InitialDashVelocity = data.DashData.InitialDashVelocity;
            statData.InitialDashDuration = data.DashData.InitalDashDuration;
            statData.DashSpeedHoldPercentage = data.DashData.DashSpeedHoldPercentage;
            statData.DashValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.DashData is null or invalid", gameObject);

        if (data.AirMoveData != null && data.AirMoveData.IsValid())
        {
            statData.AerialXAcceleration = data.AirMoveData.AerialXAcceleration;
            statData.FastFallVelocity = data.AirMoveData.FastFallVelocity;
            statData.AerialMovementValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.AirMoveData is null or invalid", gameObject);

        if (data.GroundedJumpData != null && data.GroundedJumpData.IsValid() && data.GroundedJumpData.HasJumpSquatEnd())
        {
            statData.JumpVelocity = data.GroundedJumpData.JumpVelocity;
            statData.ShortHopVelocity = data.GroundedJumpData.ShortHopVelocity;
            statData.JumpSquatDuration = data.GroundedJumpData.GetJumpSquatDuration();
            statData.GroundedJumpValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.GroundedJumpData is null or invalid", gameObject);

        if (data.AirJumpData != null && data.AirJumpData.IsValid())
        {
            statData.AirJumpVelocity = data.AirJumpData.JumpVelocity;
            statData.AirJumpsAvailable = data.AirJumpData.AdditionalJumpsAvailable;
            statData.AerialJumpValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.AirJumpData is null or invalid", gameObject);

        if (data.WallJumpData != null && data.WallJumpData.IsValid())
        {
            statData.WallJumpVelocity = data.WallJumpData.JumpVelocity;
            statData.WallJumpAngle = data.WallJumpData.JumpAngle;
            statData.WallJumpValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.WallJumpData is null or invalid", gameObject);

        if (data.LedgeClimbData != null && data.LedgeClimbData.IsValid())
        {
            statData.LedgeClimbValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.LedgeClimbData is null or invalid", gameObject);

        if (data.WallRunData != null && data.WallRunData.IsValid() && data.WallRunData.HasJumpSquatEnd())
        {
            statData.WallRunMinTriggerSpeed = data.WallRunData.MinTriggerSpeed;
            statData.WallRunMinJumpVelocity = data.WallRunData.MinJumpVelocity;
            statData.WallRunJumpVelocity = data.WallRunData.JumpVelocity;
            statData.WallRunValid = true;
        }
        else
            Debug.LogWarning(gameObject.name + "'s MovementData.WallRunData is null or invalid", gameObject);

        if (data.ClimbData != null && data.ClimbData.IsValid())
        {
            statData.ClimbSpeed = data.ClimbData.ClimbSpeed;
            statData.ClimbJumpOffVelocity = data.ClimbData.JumpOffVelocity;
            statData.ClimbValid = true;
        }
        else if (data.ClimbData != null)
            Debug.LogWarning(gameObject.name + "'s MovementData.ClimbData is invalid", gameObject);

        return statData;
    }

    #endregion


    #region Runtime Data Change

    private void SubscribeToRuntimeDataChanges()
    {
        #if UNITY_EDITOR

        baseSceneObjectData.OnChangedEvent += OnDataChanged;

        SubscribeToAnimationCollection(baseSceneObjectData.AnimationCollection);
        SubscribeToMovementCollection(baseSceneObjectData.MovementCollection);

        #endif
    }

    private void UnsubscribeFromRuntimeDataChanges()
    {
        #if UNITY_EDITOR

        baseSceneObjectData.OnChangedEvent -= OnDataChanged;

        UnsubscribeFromAnimationCollection(baseSceneObjectData.AnimationCollection);
        UnsubscribeFromMovementCollection(baseSceneObjectData.MovementCollection);

        #endif
    }


    #region Base-Animation Data
    
    private void SubscribeToAnimationCollection(BaseAnimationCollection animationData)
    {
        #if UNITY_EDITOR
        if (animationData == null) return;

        if (animationData.GroundIdleAnimation != null)
            animationData.GroundIdleAnimation.OnChangedEvent += OnDataChanged;
        if (animationData.AirIdleAnimation != null)
            animationData.AirIdleAnimation.OnChangedEvent += OnDataChanged;
        if (animationData.HitStunAnimation != null)
            animationData.HitStunAnimation.OnChangedEvent += OnDataChanged;
        #endif
    }

    private void UnsubscribeFromAnimationCollection(BaseAnimationCollection animationData)
    {
        #if UNITY_EDITOR
        if (animationData == null) return;

        if (animationData.GroundIdleAnimation != null)
            animationData.GroundIdleAnimation.OnChangedEvent -= OnDataChanged;
        if (animationData.AirIdleAnimation != null)
            animationData.AirIdleAnimation.OnChangedEvent -= OnDataChanged;
        if (animationData.HitStunAnimation != null)
            animationData.HitStunAnimation.OnChangedEvent -= OnDataChanged;
        #endif
    }

    #endregion


    #region  Movement Data
    
    private void SubscribeToMovementCollection(MovementDataCollection movementData)
    {
        #if UNITY_EDITOR
        if (movementData == null) return;

        movementData.OnChangedEvent += OnMovementCollectionChanged;
        SubscribeToMovementData(movementData);
        #endif
    }

    private void UnsubscribeFromMovementCollection(MovementDataCollection movementData)
    {
        #if UNITY_EDITOR
        if (movementData == null) return;

        movementData.OnChangedEvent -= OnMovementCollectionChanged;
        UnsubscribeFromMovementData(movementData);
        #endif
    }

    private void SubscribeToMovementData(MovementDataCollection movementData)
    {
        #if UNITY_EDITOR
        if (movementData == null) return;

        if (movementData.MoveData != null)       movementData.MoveData.OnChangedEvent       += OnDataChanged;
        if (movementData.DashData != null)       movementData.DashData.OnChangedEvent       += OnDataChanged;
        if (movementData.AirMoveData != null)    movementData.AirMoveData.OnChangedEvent    += OnDataChanged;
        if (movementData.GroundedJumpData != null)       movementData.GroundedJumpData.OnChangedEvent       += OnDataChanged;
        if (movementData.AirJumpData != null)    movementData.AirJumpData.OnChangedEvent    += OnDataChanged;
        if (movementData.WallJumpData != null)   movementData.WallJumpData.OnChangedEvent   += OnDataChanged;
        if (movementData.LedgeClimbData != null) movementData.LedgeClimbData.OnChangedEvent += OnDataChanged;
        if (movementData.WallRunData != null)    movementData.WallRunData.OnChangedEvent    += OnDataChanged;
        if (movementData.ClimbData != null)      movementData.ClimbData.OnChangedEvent      += OnDataChanged;
        #endif
    }

    private void UnsubscribeFromMovementData(MovementDataCollection movementData)
    {
        #if UNITY_EDITOR
        if (movementData == null) return;

        if (movementData.MoveData != null)       movementData.MoveData.OnChangedEvent       -= OnDataChanged;
        if (movementData.DashData != null)       movementData.DashData.OnChangedEvent       -= OnDataChanged;
        if (movementData.AirMoveData != null)    movementData.AirMoveData.OnChangedEvent    -= OnDataChanged;
        if (movementData.GroundedJumpData != null)       movementData.GroundedJumpData.OnChangedEvent       -= OnDataChanged;
        if (movementData.AirJumpData != null)    movementData.AirJumpData.OnChangedEvent    -= OnDataChanged;
        if (movementData.WallJumpData != null)   movementData.WallJumpData.OnChangedEvent   -= OnDataChanged;
        if (movementData.LedgeClimbData != null) movementData.LedgeClimbData.OnChangedEvent -= OnDataChanged;
        if (movementData.WallRunData != null)    movementData.WallRunData.OnChangedEvent    -= OnDataChanged;
        if (movementData.ClimbData != null)      movementData.ClimbData.OnChangedEvent      -= OnDataChanged;
        #endif
    }

    private void OnMovementCollectionChanged()
    {
        #if UNITY_EDITOR
        UnsubscribeFromMovementData(baseSceneObjectData.MovementCollection);
        SubscribeToMovementData(baseSceneObjectData.MovementCollection);
        #endif

        OnDataChanged();
    }

    #endregion
    
    
    private void OnDataChanged()
    {
        if (baseSceneObjectData.IsValid())
            SetSceneObjectBaseStats();
        else
            Debug.Log("StatHandler: Change to SceneObject Base Data is not valid", gameObject);
    }

    #endregion
}
