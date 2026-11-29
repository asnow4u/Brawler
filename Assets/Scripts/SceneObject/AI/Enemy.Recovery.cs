using UnityEngine;

/// <summary>
/// Recovery gate for the enemy: a single ready time that blocks attacks and weapon swaps while engaged.
/// Engaging, landing, leaving hitstun or stagger, equipping a weapon and finishing an attack each push
/// the ready time later by their cooldown. Entering hitstun or stagger clears it. Open when no cooldown
/// data is assigned.
/// </summary>
internal abstract partial class Enemy
{
    [Header("Recovery")]
    [SerializeField] private EnemyCooldownData cooldownData;

    private float recoveryReadyTime;
    private AttackState lastAttackState = AttackState.Null;
    private ActionState lastActionState = ActionState.Null;

    protected bool IsRecovered => Time.time >= recoveryReadyTime;


    #region Initialize

    private void InitializeRecovery()
    {
        if (cooldownData == null)
            Debug.LogError($"{name} has no Enemy Cooldown Data assigned.", this);

        if (attack != null)
            attack.AttackStateChangedEvent += OnAttackStateChanged;

        if (actionState != null)
        {
            actionState.ActionStateChangedEvent += OnActionStateChanged;
            actionState.GroundedStateChangedEvent += OnGroundedStateChanged;
        }
    }

    private void ReleaseRecovery()
    {
        if (attack != null)
            attack.AttackStateChangedEvent -= OnAttackStateChanged;

        if (actionState != null)
        {
            actionState.ActionStateChangedEvent -= OnActionStateChanged;
            actionState.GroundedStateChangedEvent -= OnGroundedStateChanged;
        }
    }

    #endregion


    #region Events

    /// <summary>Delays by the attack cooldown when an attack ends outside of hitstun and stagger.</summary>
    private void OnAttackStateChanged(AttackState attackState)
    {
        bool ended = attackState == AttackState.Null && lastAttackState != AttackState.Null;
        lastAttackState = attackState;

        if (!ended || actionState == null)
        {
            if (ended)
                DelayRecovery(cooldownData?.Attack);

            return;
        }

        ActionState current = actionState.CurActionState;

        if (current != ActionState.HitStun && current != ActionState.Stagger)
            DelayRecovery(cooldownData?.Attack);
    }

    /// <summary>
    /// Clears the gate on entering hitstun or stagger, and delays by the matching end cooldown on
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

    private void OnEngageStarted()
    {
        DelayRecovery(cooldownData?.Engage);
    }

    private void OnWeaponEquipped()
    {
        DelayRecovery(cooldownData?.WeaponSwap);
    }

    #endregion


    #region Gate

    /// <summary>Pushes the ready time to the cooldown's rolled length from now, never earlier than it already is.</summary>
    private void DelayRecovery(Cooldown cooldown)
    {
        if (cooldown == null)
            return;

        recoveryReadyTime = Mathf.Max(recoveryReadyTime, Time.time + cooldown.Roll());
    }

    private void ClearRecovery()
    {
        recoveryReadyTime = 0f;
    }

    #endregion
}
