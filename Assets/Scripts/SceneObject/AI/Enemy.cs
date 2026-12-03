using UnityEngine;

/// <summary>
/// Base enemy brain. Runs awareness and the engagement state machine from its behavior data. Subclasses
/// decide what the enemy does in each state through the state handlers, and may override UpdateState to
/// change state themselves.
///
/// Engages the player on sight within range of itself, searches the last known position when sight
/// is lost or when hit, then returns home. Holds a chase until the player leaves the disengage range
/// of its home. With Idle Behavior None both radii are measured from the enemy and it stops where it is.
///
/// While alerted without sight it moves toward the alerted position. An alert that ignores the leash
/// also lets sight engage at any range. While engaged it broadcasts the player's position to every
/// alertable scene object within its broadcast radius.
///
/// Fleeing is entered only through SetState. A fleeing enemy paths away from the player and ignores
/// sight and alerts. It returns home once the player has stayed outside its engage radius for the flee
/// clear duration. Being hit while fleeing keeps it fleeing.
/// </summary>
internal abstract partial class Enemy : SceneObject, IAimTarget, IAlertable
{
    protected enum EnemyState { Idle, Engaged, Alerted, Searching, Returning, Fleeing }

    [Header("Behavior")]
    [SerializeField] private EnemyBehaviorData behaviorData;

    private Player player;
    private IActionState playerActionState;
    private EnemyState state = EnemyState.Idle;

    private Vector3 lastKnownPlayerPosition;
    private bool waitingAtLastKnown;
    private float searchWaitStartTime;

    private bool wasInHitStun;

    private bool playerClearOfFlee;
    private float fleeClearStartTime;
    private float nextFleeRepathTime;

    protected EnemyState State => state;
    protected bool IsAware => state == EnemyState.Engaged || state == EnemyState.Alerted;
    protected Vector3 LastKnownPlayerPosition => lastKnownPlayerPosition;
    protected LayerMask SightBlockingMask => behaviorData.SightBlockingMask;
    protected bool IsPlayerGrounded => playerActionState == null || playerActionState.CurGroundedState == GroundedState.Grounded;
    protected float PlayerFeetY => player != null ? player.Bounds.min.y : 0f;
    protected Player TargetPlayer => player;


    #region Initialize

    protected override void Awake()
    {
        base.Awake();

        if (behaviorData == null)
        {
            Debug.LogError($"{name} has no Enemy Behavior Data assigned.", this);
            behaviorData = ScriptableObject.CreateInstance<EnemyBehaviorData>();
        }

        InitializeInput();
        InitializeMovement();
        InitializeAttack();
        InitializeNavigation();
        InitializeWeapons();
        InitializeActionRecovery();
        InitializeAlert();
    }

    protected virtual void Start()
    {
        StartNavigation();
    }

    protected override void OnDestroy()
    {
        ReleaseWeapons();
        ReleaseActionRecovery();

        base.OnDestroy();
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

        CheckForHit();
        UpdateState();

        if (IsAware)
            MarkAware();

        ApplyState();

        if (state == EnemyState.Engaged)
            Broadcast();

        TickNavigation();
    }

    /// <summary>Called on the tick the enemy enters hitstun.</summary>
    protected virtual void OnHitStunStarted() { }

    /// <summary>
    /// Marks where the enemy was hit as the last known position and starts searching there. A fleeing
    /// enemy keeps fleeing. Counts as being aware of the player.
    /// </summary>
    private void CheckForHit()
    {
        bool inHitStun = IsInHitStun;

        if (inHitStun && !wasInHitStun)
        {
            EndAlertPause();
            MarkAware();

            if (state == EnemyState.Fleeing)
                playerClearOfFlee = false;
            else
                BeginSearch(transform.position);

            OnHitStunStarted();
        }

        wasInHitStun = inHitStun;
    }

    #endregion


    #region State Changes

    /// <summary>
    /// Updates fleeing while fleeing. Otherwise engages on sight, follows an active alert, drops to
    /// searching when both are lost, then runs the search.
    /// </summary>
    protected virtual void UpdateState()
    {
        if (state == EnemyState.Fleeing)
        {
            UpdateFleeing();
            return;
        }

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
    /// Changes the engagement state. Entering Searching restarts the wait at the last known position, and
    /// entering Fleeing restarts its clear time and choice of destination.
    /// </summary>
    protected void SetState(EnemyState newState)
    {
        waitingAtLastKnown = false;

        if (newState == EnemyState.Fleeing)
        {
            playerClearOfFlee = false;
            nextFleeRepathTime = 0f;
        }

        state = newState;
    }

    /// <summary>
    /// Enters an aware state. Coming from Idle, Searching or Returning without an alert that ignores the
    /// leash starts the alert reaction, once the enemy has been unaware for the alert rearm time.
    /// </summary>
    private void EnterAware(EnemyState awareState, bool leashIgnored)
    {
        bool fromUnaware = state == EnemyState.Idle || state == EnemyState.Searching || state == EnemyState.Returning;

        if (!leashIgnored && fromUnaware && IsAlertReactionRearmed)
            StartAlertReaction();

        SetState(awareState);
    }

    private void BeginSearch(Vector3 position)
    {
        lastKnownPlayerPosition = position;
        SetState(EnemyState.Searching);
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

        if (Time.time - searchWaitStartTime > behaviorData.SearchWaitDuration)
            SetState(EnemyState.Returning);
    }

    /// <summary>Returns home once the player has stayed outside the engage radius for the flee clear duration, or when there is no player.</summary>
    private void UpdateFleeing()
    {
        if (!TryGetPlayer())
        {
            SetState(EnemyState.Returning);
            return;
        }

        if (IsWithinOfSelf(player.Bounds.center, behaviorData.EngageRadius))
        {
            playerClearOfFlee = false;
            return;
        }

        if (!playerClearOfFlee)
        {
            playerClearOfFlee = true;
            fleeClearStartTime = Time.time;
            return;
        }

        if (Time.time - fleeClearStartTime >= behaviorData.FleeClearDuration)
            SetState(EnemyState.Returning);
    }

    #endregion


    #region State Handlers

    /// <summary>Holds the alert pause while aware, otherwise runs the handler for the current state.</summary>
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
                HandleAlerted(lastKnownPlayerPosition);
                break;

            case EnemyState.Searching:
                HandleSearching();
                break;

            case EnemyState.Returning:
                HandleReturning();
                break;

            case EnemyState.Fleeing:
                HandleFleeing();
                break;

            default:
                HandleIdle();
                break;
        }
    }

    /// <summary>Rechecks reachability, then runs the recovering handler while waiting out action recovery and the engaged handler otherwise.</summary>
    private void ApplyEngaged()
    {
        if (player == null)
        {
            StopMoving();
            return;
        }

        Vector3 playerCenter = player.Bounds.center;

        UpdateReachability(playerCenter);

        if (!IsAttacking && !IsRecovered)
        {
            HandleRecovering(playerCenter);
            return;
        }

        HandleEngaged(playerCenter);
    }

    /// <summary>What the enemy does each tick while engaged with the player and recovered.</summary>
    protected abstract void HandleEngaged(Vector3 playerCenter);

    /// <summary>What the enemy does each tick while engaged and waiting out action recovery. Holds still facing the player.</summary>
    protected virtual void HandleRecovering(Vector3 playerCenter)
    {
        StopMoving();

        if (!IsFacing(playerCenter))
            FaceToward(playerCenter);
    }

    /// <summary>What the enemy does each tick while alerted without sight of the player. Moves toward the player's position.</summary>
    protected virtual void HandleAlerted(Vector3 playerPosition)
    {
        MoveTo(playerPosition);
    }

    /// <summary>What the enemy does each tick while searching. Moves to the last known position, then holds still there.</summary>
    protected virtual void HandleSearching()
    {
        if (waitingAtLastKnown)
            StopMoving();
        else
            MoveTo(lastKnownPlayerPosition);
    }

    /// <summary>What the enemy does each tick while returning. Paths home, then goes idle.</summary>
    protected virtual void HandleReturning()
    {
        if (MoveHome())
            SetState(EnemyState.Idle);
    }

    /// <summary>What the enemy does each tick while idle. Follows its idle behavior.</summary>
    protected virtual void HandleIdle()
    {
        FollowIdleRoute();
    }

    /// <summary>
    /// What the enemy does each tick while fleeing. Paths away from the player, choosing a destination on
    /// an interval, and holds facing the player when there is nowhere to go.
    /// </summary>
    protected virtual void HandleFleeing()
    {
        if (player == null)
        {
            StopMoving();
            return;
        }

        if (Time.time < nextFleeRepathTime)
            return;

        nextFleeRepathTime = Time.time + behaviorData.FleeRepathInterval;

        Vector3 playerCenter = player.Bounds.center;

        if (TryFindFleeDestination(playerCenter, behaviorData.FleeDistance, out Vector3 destination))
        {
            MoveTo(destination);
            return;
        }

        StopMoving();

        if (!IsFacing(playerCenter))
            FaceToward(playerCenter);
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

        bool inRange = IsWithinOfSelf(playerCenter, behaviorData.EngageRadius)
                    || (pursuing && IsWithinOfHome(playerCenter, behaviorData.DisengageRadius));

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

    protected bool IsWithinOfSelf(Vector3 position, float radius)
    {
        return Vector3.Distance(Bounds.center, position) <= radius;
    }

    private bool HasSightTo(Vector3 position)
    {
        return !Physics.Linecast(Bounds.center, position, behaviorData.SightBlockingMask, QueryTriggerInteraction.Ignore);
    }

    #endregion
}
