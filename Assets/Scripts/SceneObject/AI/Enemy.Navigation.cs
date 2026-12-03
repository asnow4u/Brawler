using UnityEngine;

/// <summary>
/// Navigation for the enemy: moves through a NavAgent when one is present, onto ground or onto climbables,
/// owns its idle behavior and home, finds where to flee to, and tracks whether the player can be reached.
/// Applies the nav agent's intent to movement input each tick, with held facing and vertical input taking
/// its place for that tick.
/// </summary>
internal abstract partial class Enemy
{
    private const int FleeDistanceSteps = 4;

    [Header("Navigation")]
    [Tooltip("Time between checks of whether the player can be reached, in seconds.")]
    [SerializeField] private float reachCheckInterval = 0.5f;

    // Optional Components
    private NavAgent navAgent;
    private IEnemyIdleBehavior idleBehavior;

    // Vertical input applied for one tick in place of the nav agent's. Zero when unused.
    private float verticalHold;

    private bool playerReachable = true;
    private float nextReachCheckTime;

    protected bool CanNavigate => navAgent != null;
    protected bool PlayerReachable => playerReachable;

    /// <summary>Whether the nav agent is getting onto, climbing, or getting off a climbable.</summary>
    protected bool IsNavigatingClimbable => CanNavigate && navAgent.IsTraversingClimbable;

    /// <summary>
    /// While true the nav agent is not ticked and only held overrides drive movement input. Ignored while the
    /// nav agent is traversing a climbable.
    /// </summary>
    protected virtual bool NavigationSuspended => false;


    #region Initialize

    private void InitializeNavigation()
    {
        navAgent = GetComponent<NavAgent>();
        idleBehavior = CreateIdleBehavior();
    }

    private void StartNavigation()
    {
        idleBehavior?.Initialize(transform.position);
    }

    private IEnemyIdleBehavior CreateIdleBehavior()
    {
        switch (behaviorData.IdleBehavior)
        {
            case EnemyIdleBehavior.Post:
                return new EnemyPost(transform);

            case EnemyIdleBehavior.Patrol:
                return new EnemyPatrol(transform, behaviorData.Patrol);

            default:
                return null;
        }
    }

    #endregion


    #region Movement

    protected void MoveTo(Vector3 destination)
    {
        if (CanNavigate)
            navAgent.SetDestination(destination);
    }

    protected void StopMoving()
    {
        if (CanNavigate)
            navAgent.Stop();
    }

    /// <summary>Holds vertical input for this tick in place of the nav agent's.</summary>
    protected void HoldVertical(float direction)
    {
        verticalHold = Mathf.Clamp(direction, -1f, 1f);
    }

    /// <summary>Whether the nav agent has a route to a position. False without a nav agent.</summary>
    protected bool CanReachPosition(Vector3 position)
    {
        return CanNavigate && navAgent.CanReach(position);
    }

    /// <summary>
    /// Paths onto the climbable and climbs until the center is at the given height, holding there. True once
    /// there. False without a nav agent.
    /// </summary>
    protected bool MoveToClimbable(Climbable climbable, float centerY)
    {
        if (!CanNavigate || climbable == null)
            return false;

        navAgent.SetClimbableDestination(climbable, climbable.X, centerY);
        return navAgent.HasArrived;
    }

    /// <summary>Whether the nav agent can get onto the climbable and hold with its center at the given height. False without a nav agent.</summary>
    protected bool CanReachClimbable(Climbable climbable, float centerY)
    {
        return CanNavigate && climbable != null && navAgent.CanReachClimbable(climbable, climbable.X, centerY);
    }

    /// <summary>The run of ground under the enemy it can walk along. False without a nav agent or ground.</summary>
    protected bool TryGetGroundSpan(out float minX, out float maxX, out float surfaceY)
    {
        minX = maxX = surfaceY = 0f;

        return CanNavigate && navAgent.TryGetGroundSpan(out minX, out maxX, out surfaceY);
    }

    /// <summary>True once the agent has arrived, given up, or when there is no agent at all.</summary>
    private bool HasFinishedMoving()
    {
        return !CanNavigate || navAgent.HasArrived || navAgent.GaveUp;
    }

    /// <summary>Ticks the nav agent unless suspended and applies its intent to movement input. Does nothing without a nav agent.</summary>
    private void TickNavigation()
    {
        if (!CanNavigate)
            return;

        bool suspended = NavigationSuspended && !navAgent.IsTraversingClimbable;

        ApplyNavIntent(suspended ? NavIntent.None : navAgent.Tick());
    }

    /// <summary>
    /// Applies a navigation intent to movement input, pressing or releasing jump when HoldJump changes.
    /// A facing request replaces the horizontal input and a vertical hold replaces the vertical input
    /// for this tick.
    /// </summary>
    private void ApplyNavIntent(NavIntent intent)
    {
        float horizontal = faceDirection != 0f ? faceDirection : intent.Horizontal;
        float vertical = verticalHold != 0f ? verticalHold : intent.Vertical;
        faceDirection = 0f;
        verticalHold = 0f;

        SetMovement(new Vector2(horizontal, vertical));

        if (intent.HoldJump == IsJumpHeld)
            return;

        if (intent.HoldJump)
            PressJump();
        else
            ReleaseJump();
    }

    #endregion


    #region Home

    /// <summary>
    /// Paths home. True once home is reached, or when there is no home or nav agent. Adopts the current
    /// position as home when home cannot be reached.
    /// </summary>
    protected bool MoveHome()
    {
        if (idleBehavior == null || !CanNavigate)
            return true;

        if (navAgent.GaveUp)
        {
            idleBehavior.ReHome(transform.position);
            return true;
        }

        navAgent.SetDestination(idleBehavior.GetReturnDestination(transform.position));

        return navAgent.HasArrived;
    }

    /// <summary>Follows the idle behavior's route, or stands still when it has none.</summary>
    protected void FollowIdleRoute()
    {
        if (!CanNavigate)
            return;

        if (idleBehavior != null && idleBehavior.TryGetIdleDestination(transform.position, navAgent.HasArrived, navAgent.GaveUp, out Vector3 destination))
        {
            navAgent.SetDestination(destination);
            return;
        }

        navAgent.Stop();
    }

    /// <summary>Distance is measured from home, or from the enemy when it has none.</summary>
    private bool IsWithinOfHome(Vector3 position, float radius)
    {
        float distance = idleBehavior != null
            ? idleBehavior.DistanceFrom(position)
            : Vector3.Distance(Bounds.center, position);

        return distance <= radius;
    }

    #endregion


    #region Flee

    /// <summary>
    /// A reachable point on the side of the enemy away from a threat, at the enemy's feet height. Tries the
    /// full distance first, then shorter ones, then the far end of the ground under the enemy. False
    /// without a nav agent or when none of these lead anywhere.
    /// </summary>
    protected bool TryFindFleeDestination(Vector3 threat, float distance, out Vector3 destination)
    {
        destination = Vector3.zero;

        if (!CanNavigate)
            return false;

        float side = Bounds.center.x >= threat.x ? 1f : -1f;
        float feetY = Bounds.min.y + 0.1f;

        for (int step = FleeDistanceSteps; step >= 1; step--)
        {
            Vector3 candidate = new Vector3(Bounds.center.x + side * distance * step / FleeDistanceSteps, feetY, 0f);

            if (!navAgent.CanReach(candidate))
                continue;

            destination = candidate;
            return true;
        }

        if (!navAgent.TryGetGroundSpan(out float minX, out float maxX, out float surfaceY))
            return false;

        float endX = side > 0f ? maxX : minX;

        if (Mathf.Abs(endX - Bounds.center.x) < 0.1f)
            return false;

        destination = new Vector3(endX, surfaceY + 0.1f, 0f);
        return true;
    }

    #endregion


    #region Reachability

    /// <summary>Rechecks whether the player can be reached, at most once per reach check interval.</summary>
    private void UpdateReachability(Vector3 playerCenter)
    {
        if (Time.time < nextReachCheckTime)
            return;

        nextReachCheckTime = Time.time + reachCheckInterval;
        playerReachable = CanNavigate && navAgent.CanReach(playerCenter);
    }

    #endregion
}
