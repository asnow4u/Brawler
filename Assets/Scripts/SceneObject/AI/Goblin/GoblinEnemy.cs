using UnityEngine;

/// <summary>
/// Charges the player once engaged. When the player is grounded, level with the enemy and within
/// charge range horizontally, charges toward them with the forward attack on a cooldown; when out of
/// range, walks toward them. When the player cannot be reached, stands on a different level, or has
/// been airborne past the switch delay, uses the enemy's ranged behavior. A charge runs to its end once
/// started. Attacks only while grounded.
/// </summary>
internal class GoblinEnemy : Enemy
{
    [Header("Charge")]
    [Tooltip("Horizontal distance to the player within which the enemy charges, in world units.")]
    [SerializeField] private float chargeRange = 8f;
    [Tooltip("Largest difference between the enemy's and the player's feet at which the player counts as level, in world units.")]
    [SerializeField] private float levelTolerance = 1f;
    [SerializeField] private Cooldown chargeCooldown = new Cooldown(1.5f, 0.75f);

    [Header("Ranged Switch")]
    [Tooltip("How long the player must be airborne before the enemy switches to ranged, in seconds.")]
    [SerializeField] private float airborneSwitchDelay = 0.3f;

    private float playerAirborneTime;


    protected override void Start()
    {
        base.Start();

        chargeCooldown.Stagger();
    }


    #region Behavior

    protected override void OnEngaged(Vector3 playerCenter)
    {
        UpdatePlayerAirborneTime();

        if (IsAttacking)
        {
            StopMoving();
            return;
        }

        if (ShouldUseRanged())
            EngageRanged(playerCenter);
        else
            EngageCharge(playerCenter);
    }

    private void UpdatePlayerAirborneTime()
    {
        if (IsPlayerGrounded)
            playerAirborneTime = 0f;
        else
            playerAirborneTime += Time.fixedDeltaTime;
    }

    /// <summary>True when the player cannot be reached, has been airborne past the delay, or stands on a different level.</summary>
    private bool ShouldUseRanged()
    {
        if (!PlayerReachable)
            return true;

        if (!IsPlayerGrounded)
            return playerAirborneTime >= airborneSwitchDelay;

        return !IsPlayerLevel();
    }

    /// <summary>Closes on the player and charges, switching away from a ranged weapon first.</summary>
    private void EngageCharge(Vector3 playerCenter)
    {
        if (HasRangedWeaponEquipped)
        {
            RequestWeaponSwap();
            MoveTo(LastKnownPlayerPosition);
            return;
        }

        if (TryCharge(playerCenter))
        {
            StopMoving();
            return;
        }

        MoveTo(LastKnownPlayerPosition);
    }

    #endregion


    #region Charge

    /// <summary>
    /// Charges toward the player when both are grounded and level, the player is within charge range
    /// and the cooldown is ready. True while the enemy should hold position.
    /// </summary>
    private bool TryCharge(Vector3 playerCenter)
    {
        if (!IsGrounded || !IsPlayerGrounded || !IsPlayerLevel())
            return false;

        if (Mathf.Abs(playerCenter.x - Bounds.center.x) > chargeRange)
            return false;

        if (!chargeCooldown.IsReady)
            return true;

        PressAttack(playerCenter.x >= Bounds.center.x ? Vector2.right : Vector2.left);
        chargeCooldown.Trigger();

        return true;
    }

    private bool IsPlayerLevel()
    {
        return Mathf.Abs(PlayerFeetY - Bounds.min.y) <= levelTolerance;
    }

    #endregion


    #region Gizmos

    protected override void DrawArchetypeGizmos()
    {
        Gizmos.color = Color.red;

        Vector3 center = new Vector3(Bounds.center.x, Bounds.min.y, Bounds.center.z);
        Vector3 size = new Vector3(chargeRange * 2f, levelTolerance * 2f, 0.1f);

        Gizmos.DrawWireCube(center, size);
    }

    #endregion
}
