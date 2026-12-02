using UnityEngine;

/// <summary>
/// Base enemy brain. Runs awareness and the state machine, and moves through a NavAgent when one is
/// present. Subclasses decide what the enemy does once engaged.
///
/// Engages the player on sight within range of itself, searches the last known position when sight
/// is lost or when hit, then returns home. Holds a chase until the player leaves the disengage range
/// of its home. With Home Mode None both radii are measured from the enemy and it stops where it is.
///
/// While alerted without sight it moves toward the alerted position. An alert that ignores the leash
/// also lets sight engage at any range. While engaged it broadcasts the player's position to every
/// alertable scene object within its broadcast radius.
///
/// Becoming engaged or alerted from Idle or Returning starts the alert reaction, unless an alert that
/// ignores the leash is active.
/// </summary>
internal abstract partial class Enemy : SceneObject, IAimTarget, IAlertable
{
    protected enum EnemyState { Idle, Engaged, Alerted, Searching, Returning }

    private static readonly Color EngageColor = Color.yellow;
    private static readonly Color DisengageColor = new Color(1f, 0.5f, 0f);
    private static readonly Color SearchColor = new Color(1f, 0.6f, 0f);
    private static readonly Color AlertedColor = Color.magenta;
    private static readonly Color BroadcastColor = new Color(1f, 0f, 1f, 0.35f);

    [Header("Home")]
    [SerializeField] private EnemyHomeMode homeMode = EnemyHomeMode.Post;
    [Tooltip("Used when Home Mode is Patrol.")]
    [SerializeField] private PatrolSettings patrol = new PatrolSettings();

    [Header("Awareness")]
    [Tooltip("Distance from the enemy at which the player is engaged, in world units.")]
    [SerializeField] private float engageRadius = 12f;
    [Tooltip("Distance from home at which a chase is released, in world units.")]
    [SerializeField] private float disengageRadius = 18f;
    [Tooltip("Distance from the enemy within which it alerts others to the player while engaged, in world units. 0 disables broadcasting.")]
    [Min(0f)]
    [SerializeField] private float broadcastRadius = 22f;
    [Tooltip("How long the enemy waits at the player's last known position before returning, in seconds.")]
    [SerializeField] private float searchWaitDuration = 1f;
    [Tooltip("Layers that block sight.")]
    [SerializeField] private LayerMask sightBlockingMask;

    [Header("Debug")]
    [Tooltip("When set, the enemy paths to this instead of running its behavior.")]
    [SerializeField] private Transform debugTarget;
    [SerializeField] private bool drawAwareness = false;

    // Optional Components
    private NavAgent navAgent;
    private IEnemyHome home;
    private IActionState actionState;
    private IAttack attack;

    private Player player;
    private IActionState playerActionState;
    private EnemyState state = EnemyState.Idle;

    private Vector3 lastKnownPlayerPosition;
    private bool waitingAtLastKnown;
    private float searchWaitStartTime;

    private bool wasInHitStun;

    // Vertical input applied for one tick in place of the nav agent's. Zero when unused.
    private float verticalHold;

    protected EnemyState State => state;
    protected bool IsAware => state == EnemyState.Engaged || state == EnemyState.Alerted;
    protected Vector3 LastKnownPlayerPosition => lastKnownPlayerPosition;
    protected LayerMask SightBlockingMask => sightBlockingMask;
    protected bool CanNavigate => navAgent != null;
    protected bool IsAttacking => attack != null && attack.CurAttackState != AttackState.Null;
    protected bool IsGrounded => actionState == null || actionState.CurGroundedState == GroundedState.Grounded;
    protected bool IsPlayerGrounded => playerActionState == null || playerActionState.CurGroundedState == GroundedState.Grounded;
    protected float PlayerFeetY => player != null ? player.Bounds.min.y : 0f;
    protected Player TargetPlayer => player;

    /// <summary>While true the nav agent is not ticked and only held overrides drive movement input.</summary>
    protected virtual bool NavigationSuspended => false;


    #region Initialize

    protected override void Awake()
    {
        base.Awake();

        InitializeInput();
        InitializeWeapons();

        // Optional Components
        navAgent = GetComponent<NavAgent>();
        actionState = GetComponent<IActionState>();
        attack = GetComponent<IAttack>();

        InitializeRecovery();
        InitializeAlert();

        home = CreateHome();
    }

    private void Reset()
    {
        sightBlockingMask = LayerMask.GetMask("Environment");
    }

    protected virtual void Start()
    {
        home?.Initialize(transform.position);
    }

    private IEnemyHome CreateHome()
    {
        switch (homeMode)
        {
            case EnemyHomeMode.Post:
                return new EnemyPost(transform);

            case EnemyHomeMode.Patrol:
                return new EnemyPatrol(transform, patrol);

            default:
                return null;
        }
    }

    #endregion


    #region Brain

    protected virtual void FixedUpdate()
    {
        Think();
    }

    /// <summary>Runs the behavior, then applies the navigation intent to movement input. Skipped while debug input is active.</summary>
    protected virtual void Think()
    {
        if (DebugInputActive)
            return;

        if (debugTarget != null && CanNavigate)
        {
            navAgent.SetDestination(debugTarget.position);
        }
        else
        {
            CheckForHit();
            UpdateState();
            ApplyState();

            if (state == EnemyState.Engaged)
                Broadcast();
        }

        if (CanNavigate)
            ApplyNavIntent(NavigationSuspended ? NavIntent.None : navAgent.Tick());
    }

    /// <summary>What the enemy does each tick while engaged with the player.</summary>
    protected abstract void OnEngaged(Vector3 playerCenter);

    /// <summary>What the enemy does each tick while engaged and waiting out its recovery. Holds still facing the player.</summary>
    protected virtual void OnRecovering(Vector3 playerCenter)
    {
        StopMoving();

        if (!IsFacing(playerCenter))
            FaceToward(playerCenter);
    }

    /// <summary>Called on the tick the enemy enters hitstun.</summary>
    protected virtual void OnHitStunStarted() { }

    /// <summary>Marks where the enemy was hit as the last known position and starts searching there.</summary>
    private void CheckForHit()
    {
        bool inHitStun = actionState != null && actionState.CurActionState == ActionState.HitStun;

        if (inHitStun && !wasInHitStun)
        {
            EndAlertPause();
            BeginSearch(transform.position);
            OnHitStunStarted();
        }

        wasInHitStun = inHitStun;
    }

    /// <summary>
    /// Engages on sight, otherwise follows an active alert, drops to searching when both are lost, then
    /// runs the search.
    /// </summary>
    private void UpdateState()
    {
        bool alerted = HasActiveAlert;
        bool leashIgnored = alerted && alertIgnoresLeash;

        if (CanEngagePlayer(leashIgnored))
        {
            EnterAware(EnemyState.Engaged, leashIgnored);
            lastKnownPlayerPosition = player.Bounds.center;
            return;
        }

        if (alerted)
        {
            EnterAware(EnemyState.Alerted, leashIgnored);
            lastKnownPlayerPosition = alertPosition;
            return;
        }

        if (IsAware)
        {
            BeginSearch(lastKnownPlayerPosition);
            return;
        }

        if (state == EnemyState.Searching)
            UpdateSearch();
    }

    /// <summary>
    /// Enters an aware state, starting the engage cooldown when coming from an unaware one. Coming from
    /// Idle or Returning without an alert that ignores the leash also starts the alert reaction.
    /// </summary>
    private void EnterAware(EnemyState awareState, bool leashIgnored)
    {
        if (!IsAware)
            OnEngageStarted();

        if (!leashIgnored && (state == EnemyState.Idle || state == EnemyState.Returning))
            StartAlertReaction();

        waitingAtLastKnown = false;
        state = awareState;
    }

    private void BeginSearch(Vector3 position)
    {
        lastKnownPlayerPosition = position;
        waitingAtLastKnown = false;
        state = EnemyState.Searching;
    }

    /// <summary>Waits at the last known position once it is reached, then returns home.</summary>
    private void UpdateSearch()
    {
        if (!waitingAtLastKnown)
        {
            if (!HasFinishedMoving())
                return;

            waitingAtLastKnown = true;
            searchWaitStartTime = Time.time;
            return;
        }

        if (Time.time - searchWaitStartTime > searchWaitDuration)
            state = EnemyState.Returning;
    }

    private void ApplyState()
    {
        if (IsAware && IsAlertPaused)
        {
            HoldAlertPause();
            return;
        }

        switch (state)
        {
            case EnemyState.Engaged:
                ApplyEngaged();
                break;

            case EnemyState.Alerted:
                OnAlerted(lastKnownPlayerPosition);
                break;

            case EnemyState.Searching:
                ApplySearching();
                break;

            case EnemyState.Returning:
                ApplyReturning();
                break;

            default:
                ApplyIdle();
                break;
        }
    }

    private void ApplyEngaged()
    {
        if (player == null)
        {
            StopMoving();
            return;
        }

        UpdateReachability(player.Bounds.center);

        if (!IsAttacking && !IsRecovered)
        {
            OnRecovering(player.Bounds.center);
            return;
        }

        OnEngaged(player.Bounds.center);
    }

    private void ApplySearching()
    {
        if (waitingAtLastKnown)
            StopMoving();
        else
            MoveTo(lastKnownPlayerPosition);
    }

    /// <summary>Paths home, and adopts the current position as home when it cannot be reached.</summary>
    private void ApplyReturning()
    {
        if (home == null || !CanNavigate)
        {
            state = EnemyState.Idle;
            return;
        }

        if (navAgent.GaveUp)
        {
            home.ReHome(transform.position);
            state = EnemyState.Idle;
            return;
        }

        navAgent.SetDestination(home.GetReturnDestination(transform.position));

        if (navAgent.HasArrived)
            state = EnemyState.Idle;
    }

    private void ApplyIdle()
    {
        if (!CanNavigate)
            return;

        if (home != null && home.TryGetIdleDestination(transform.position, navAgent.HasArrived, navAgent.GaveUp, out Vector3 destination))
        {
            navAgent.SetDestination(destination);
            return;
        }

        navAgent.Stop();
    }

    #endregion


    #region Movement Helpers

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


    #region Combat Helpers

    /// <summary>Up, down or forward toward a target, from its position relative to the enemy.</summary>
    protected Vector2 AttackDirectionTo(Vector3 targetCenter, float verticalThreshold)
    {
        float verticalOffset = targetCenter.y - Bounds.center.y;

        if (verticalOffset > verticalThreshold)
            return Vector2.up;

        if (verticalOffset < -verticalThreshold)
            return Vector2.down;

        return targetCenter.x >= Bounds.center.x ? Vector2.right : Vector2.left;
    }

    protected bool IsWithinOfSelf(Vector3 position, float radius)
    {
        return Vector3.Distance(Bounds.center, position) <= radius;
    }

    #endregion


    #region Awareness

    /// <summary>
    /// Whether the player is in range and visible. Range is measured from the enemy, and also from
    /// home while already pursuing. With ignore range, only visibility is checked.
    /// </summary>
    private bool CanEngagePlayer(bool ignoreRange)
    {
        if (!TryGetPlayer())
            return false;

        Vector3 playerCenter = player.Bounds.center;

        if (ignoreRange)
            return HasSightTo(playerCenter);

        bool pursuing = IsAware || state == EnemyState.Searching;

        bool inRange = IsWithinOfSelf(playerCenter, engageRadius)
                    || (pursuing && IsWithinOfHome(playerCenter, disengageRadius));

        return inRange && HasSightTo(playerCenter);
    }

    private bool TryGetPlayer()
    {
        if (player != null)
            return true;

        player = FindFirstObjectByType<Player>();

        if (player != null)
            playerActionState = player.GetComponent<IActionState>();

        return player != null;
    }

    /// <summary>The player's center, when there is a player.</summary>
    public bool TryGetAimTarget(out Vector3 point)
    {
        point = TryGetPlayer() ? player.Bounds.center : Vector3.zero;
        return player != null;
    }

    /// <summary>Distance is measured from home, or from the enemy when it has none.</summary>
    private bool IsWithinOfHome(Vector3 position, float radius)
    {
        float distance = home != null
            ? home.DistanceFrom(position)
            : Vector3.Distance(Bounds.center, position);

        return distance <= radius;
    }

    private bool HasSightTo(Vector3 position)
    {
        return !Physics.Linecast(Bounds.center, position, sightBlockingMask, QueryTriggerInteraction.Ignore);
    }

    #endregion


    #region Debug

    private void OnDrawGizmosSelected()
    {
        if (debugTarget != null)
        {
            Gizmos.color = Color.grey;
            Gizmos.DrawLine(transform.position, debugTarget.position);
        }

        if (!drawAwareness)
            return;

        DrawAwarenessRadii();
        DrawPlayerLink();
        DrawArchetypeGizmos();
    }

    /// <summary>Gizmos specific to a subclass, drawn when awareness gizmos are on.</summary>
    protected virtual void DrawArchetypeGizmos() { }

    private void DrawAwarenessRadii()
    {
        Gizmos.color = EngageColor;
        Gizmos.DrawWireSphere(transform.position, engageRadius);

        Gizmos.color = BroadcastColor;
        Gizmos.DrawWireSphere(transform.position, broadcastRadius);

        IEnemyHome gizmoHome = home ?? CreateHome();

        if (gizmoHome != null)
        {
            gizmoHome.DrawHomeGizmos(disengageRadius);
            return;
        }

        Gizmos.color = DisengageColor;
        Gizmos.DrawWireSphere(transform.position, disengageRadius);
    }

    private void DrawPlayerLink()
    {
        if (!Application.isPlaying || player == null)
            return;

        Gizmos.color = state == EnemyState.Engaged ? Color.red
                     : state == EnemyState.Alerted ? AlertedColor
                     : state == EnemyState.Searching ? SearchColor
                     : Color.grey;
        Gizmos.DrawLine(Bounds.center, player.Bounds.center);

        if (state != EnemyState.Searching)
            return;

        Gizmos.color = SearchColor;
        Gizmos.DrawWireSphere(lastKnownPlayerPosition, 0.4f);
    }

    #endregion
}
