using UnityEngine;

/// <summary>
/// Action recovery for the enemy: a single ready time that blocks attacks and weapon swaps while engaged.
/// Landing, leaving hitstun or stagger and the alert reaction each push the ready time later. Entering
/// hitstun or stagger clears it. Open when no cooldown data is assigned.
/// </summary>
internal abstract partial class Enemy
{
    [Header("Action Recovery")]
    [SerializeField] private EnemyCooldownData cooldownData;

    private float recoveryReadyTime;
    private ActionState lastActionState = ActionState.Null;

    protected bool IsRecovered => Time.time >= recoveryReadyTime;


    #region Initialize

    private void InitializeActionRecovery()
    {
        if (cooldownData == null)
            Debug.LogError($"{name} has no Enemy Cooldown Data assigned.", this);

        if (actionState != null)
        {
            actionState.ActionStateChangedEvent += OnActionStateChanged;
            actionState.GroundedStateChangedEvent += OnGroundedStateChanged;
        }
    }

    private void ReleaseActionRecovery()
    {
        if (actionState != null)
        {
            actionState.ActionStateChangedEvent -= OnActionStateChanged;
            actionState.GroundedStateChangedEvent -= OnGroundedStateChanged;
        }
    }

    #endregion


    #region Events

    /// <summary>
    /// Clears recovery on entering hitstun or stagger, and delays by the matching end cooldown on
    /// leaving one for any other state.
    /// </summary>
    private void OnActionStateChanged(ActionState newState)
    {
        if (newState == ActionState.HitStun || newState == ActionState.Stagger)
            ClearRecovery();
        else if (lastActionState == ActionState.HitStun)
            DelayRecovery(cooldownData?.HitStunEnd);
        else if (lastActionState == ActionState.Stagger)
            DelayRecovery(cooldownData?.StaggerEnd);

        lastActionState = newState;
    }

    private void OnGroundedStateChanged(GroundedState groundedState)
    {
        if (groundedState == GroundedState.Grounded)
            DelayRecovery(cooldownData?.Landing);
    }

    #endregion


    #region Recovery

    /// <summary>Pushes the ready time to the cooldown's rolled length from now, never earlier than it already is.</summary>
    private void DelayRecovery(Cooldown cooldown)
    {
        if (cooldown == null)
            return;

        DelayRecoveryUntil(Time.time + cooldown.Roll());
    }

    /// <summary>Pushes the ready time to the given time, never earlier than it already is.</summary>
    private void DelayRecoveryUntil(float time)
    {
        recoveryReadyTime = Mathf.Max(recoveryReadyTime, time);
    }

    private void ClearRecovery()
    {
        recoveryReadyTime = 0f;
    }

    #endregion
}
