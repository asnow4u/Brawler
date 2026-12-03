using UnityEngine;

/// <summary>
/// Follows a path from the LevelNavGraph and returns a NavIntent each tick.
///   Walk, LedgeClimb - hold direction to the segment end.
///   Jump             - approach the launch point, hold jump through the arc, steer in the air.
///   Fall             - walk off the ledge, steer in the air once below it.
///   Climbable        - get onto the climbable, climb to where the route gets off, then get off onto
///                      the landing, or hold there when the destination is on the climbable.
/// While climbing on any other segment it climbs down. A path is rebuilt when the graph's links change,
/// once the agent is on the ground and not partway through a traversal.
/// </summary>
public class NavAgent : MonoBehaviour
{
    [Header("Graph")]
    [Tooltip("Found on Start from the LevelNavGraph containing the agent when empty.")]
    [SerializeField] private LevelNavGraph navGraph;

    [Header("Arrival")]
    [Tooltip("Horizontal distance from a segment end that counts as reaching it.")]
    [SerializeField] private float segmentTolerance = 0.35f;
    [Tooltip("Vertical distance from a segment's surface that counts as being on it.")]
    [SerializeField] private float verticalTolerance = 0.6f;
    [Tooltip("Horizontal distance from the final destination that counts as arrived.")]
    [SerializeField] private float destinationTolerance = 1f;

    [Header("Re-planning")]
    [Tooltip("Distance the destination must move before the path is rebuilt.")]
    [SerializeField] private float destinationMoveThreshold = 1.5f;
    [Tooltip("Minimum time between searches, in seconds.")]
    [SerializeField] private float replanCooldown = 0.25f;
    [Tooltip("Delay after hitstun before planning again, in seconds.")]
    [SerializeField] private float reengageDelay = 0.4f;
    [Tooltip("Consecutive failed attempts before the agent gives up.")]
    [SerializeField] private int maxConsecutiveFailures = 3;

    [Header("Stuck Detection")]
    [Tooltip("Time without progress before the path is abandoned, in seconds.")]
    [SerializeField] private float stuckTimeout = 1.5f;
    [Tooltip("Distance that counts as progress.")]
    [SerializeField] private float stuckProgressThreshold = 0.05f;

    [Header("Jumping")]
    [Tooltip("Fraction of standing jump reach below which a standing jump is used instead of a running one.")]
    [SerializeField] private float standingJumpSafety = 0.8f;
    [Tooltip("Distance from the launch point that counts as being on it.")]
    [SerializeField] private float launchTolerance = 0.2f;
    [Tooltip("Speed below which the agent counts as stopped for a standing jump.")]
    [SerializeField] private float standingSpeedThreshold = 0.5f;

    [Header("Debug")]
    [Tooltip("Log every plan, and the agent's traversal limits when a plan fails.")]
    [SerializeField] private bool logNavigation = false;

    [Header("Gizmos")]
    [SerializeField] private bool drawPath = true;
    [Tooltip("Draw the reachable jump boundary from the agent's position.")]
    [SerializeField] private bool drawJumpEnvelope = false;
    [Tooltip("Depth below the agent the jump boundary is drawn to, in world units.")]
    [SerializeField] private float envelopeDropDepth = 8f;

    // Distance from a climbable's X that counts as lined up with it, in world units.
    private const float ClimbableAlignTolerance = 0.15f;
    // Vertical distance from the height to climb to that counts as reaching it, in world units.
    private const float ClimbHeightTolerance = 0.15f;
    // Distance from a climbable's X within which the agent counts as being on that climbable, in world units.
    private const float OnClimbableTolerance = 0.3f;

    // Components
    private IActionState actionState;
    private IStats statHandler;
    private IMovementAction movementAction;
    private Collider ownCollider;
    private Rigidbody body;

    private MovementStatData curMovementData = null;
    private NavAgentProfile profile;

    // Destination and path
    private Vector3 destination;
    private bool hasDestination;

    // Set when the destination is on a climbable: its link owner and the center height to hold at.
    private object climbDestinationOwner;
    private float climbDestinationCenterY;
    private readonly NavPath path = new NavPath();
    private readonly NavPath reachCheckPath = new NavPath();
    private int segmentIndex;
    private int pathLinksVersion;

    // Set when the final segment completes. Cleared when the destination changes, on hitstun, or when pushed away.
    private bool arrived;

    // Planning
    private float nextPlanAllowedTime;
    private int consecutiveFailures;
    private bool givenUp;

    // Jump and fall execution
    private enum TraversalPhase { Approach, Committed, Airborne }
    private TraversalPhase phase;
    private bool runningLaunch;

    // Climbable execution
    private enum ClimbPhase { Approach, Airborne, Climbing, Exiting }
    private ClimbPhase climbPhase;

    // Stuck detection
    private float lastProgressTime;
    private Vector3 lastProgressPosition;

    // Output, rebuilt every tick
    private NavIntent intent;


    #region Public API

    public bool HasPath => path.IsValid && segmentIndex < path.Count;
    public bool HasArrived => arrived;
    public bool GaveUp => givenUp;

    /// <summary>Whether the current segment gets onto, climbs, or gets off a climbable.</summary>
    public bool IsTraversingClimbable => HasPath && path[segmentIndex].Type == NavLinkType.Climbable;

    /// <summary>Whether this agent has a route to a position. Does not change the current destination or path.</summary>
    public bool CanReach(Vector3 worldPosition)
    {
        if (navGraph == null || navGraph.Navigator == null || curMovementData == null)
            return false;

        return navGraph.Navigator.IsReachable(transform.position, worldPosition, profile, reachCheckPath);
    }

    /// <summary>
    /// The run of ground under the agent that it can walk along: the x of its left and right ends and
    /// the surface height. False when there is no ground under the agent.
    /// </summary>
    public bool TryGetGroundSpan(out float minX, out float maxX, out float surfaceY)
    {
        minX = maxX = surfaceY = 0f;

        if (navGraph == null || navGraph.Navigator == null || !navGraph.Navigator.TryResolveNode(transform.position, out int node))
            return false;

        NavGrid grid = navGraph.Grid;
        int row = grid.RowOf(node);
        int leftColumn = grid.ColumnOf(node);
        int rightColumn = leftColumn;

        while (IsWalkableForAgent(grid, leftColumn - 1, row))
            leftColumn--;

        while (IsWalkableForAgent(grid, rightColumn + 1, row))
            rightColumn++;

        minX = grid.NodePosition(leftColumn, row).x;
        maxX = grid.NodePosition(rightColumn, row).x;
        surfaceY = grid.SurfaceY(node);
        return true;
    }

    private bool IsWalkableForAgent(NavGrid grid, int column, int row)
    {
        return grid.IsGroundInBounds(column, row) && grid.Get(column, row).Clearance >= profile.Height;
    }

    /// <summary>Sets the destination. Moves shorter than destinationMoveThreshold keep the current path.</summary>
    public void SetDestination(Vector3 worldPosition)
    {
        if (hasDestination && climbDestinationOwner == null &&
            (worldPosition - destination).sqrMagnitude < destinationMoveThreshold * destinationMoveThreshold)
        {
            destination = worldPosition;
            return;
        }

        climbDestinationOwner = null;
        StartNewDestination(worldPosition);
    }

    /// <summary>
    /// Sets a destination on a climbable: onto the climbable whose links the owner added, at a center height,
    /// holding there once reached. Height changes within the climb height tolerance keep the current path.
    /// </summary>
    public void SetClimbableDestination(object owner, float x, float centerY)
    {
        if (hasDestination && climbDestinationOwner == owner &&
            Mathf.Abs(centerY - climbDestinationCenterY) <= ClimbHeightTolerance)
            return;

        climbDestinationOwner = owner;
        climbDestinationCenterY = centerY;
        StartNewDestination(new Vector3(x, centerY, 0f));
    }

    /// <summary>
    /// Whether this agent can get onto the climbable whose links the owner added and hold at a center height.
    /// Does not change the current destination or path.
    /// </summary>
    public bool CanReachClimbable(object owner, float x, float centerY)
    {
        if (navGraph == null || navGraph.Navigator == null || curMovementData == null)
            return false;

        if (IsClimbingAt(x))
            return true;

        return navGraph.Navigator.TryFindPathToClimbable(transform.position, owner, centerY, profile, reachCheckPath);
    }

    private void StartNewDestination(Vector3 worldPosition)
    {
        destination = worldPosition;
        hasDestination = true;
        givenUp = false;
        arrived = false;
        consecutiveFailures = 0;

        ClearPath();
    }

    /// <summary>Clears the destination and path.</summary>
    public void Stop()
    {
        hasDestination = false;
        arrived = false;
        ClearPath();
    }

    /// <summary>Advances path following and returns what to hold this tick.</summary>
    public NavIntent Tick()
    {
        intent = NavIntent.None;

        // Hitstun clears the path and delays re-planning.
        if (IsInHitStun())
        {
            ClearPath();
            arrived = false;
            nextPlanAllowedTime = Time.time + reengageDelay;
            return intent;
        }

        if (navGraph == null || navGraph.Navigator == null || curMovementData == null || !hasDestination || givenUp)
            return intent;

        if (HasPath && navGraph.Links.Version != pathLinksVersion && CanReplanNow())
            ClearPath();

        // Once arrived, stays put unless moved more than twice the destination tolerance away.
        if (arrived)
        {
            if (Mathf.Abs(destination.x - transform.position.x) <= destinationTolerance * 2f)
                return intent;

            arrived = false;
        }

        if (!HasPath && !TryPlan())
            return intent;

        FollowCurrentSegment();

        return intent;
    }

    #endregion


    #region Initialize

    private void Awake()
    {
        actionState = GetComponent<IActionState>();
        statHandler = GetComponent<IStats>();
        movementAction = GetComponent<IMovementAction>();
        ownCollider = GetComponent<Collider>();
        body = GetComponent<Rigidbody>();

        RegisterToEvents();
    }

    private void Start()
    {
        if (navGraph == null)
            navGraph = FindContainingGraph();

        if (navGraph == null)
            Debug.LogError("NavAgent has no LevelNavGraph assigned and is not inside one.", this);

        ResetProgress();
    }

    /// <summary>The LevelNavGraph whose bounds contain the agent, or null.</summary>
    private LevelNavGraph FindContainingGraph()
    {
        foreach (LevelNavGraph graph in FindObjectsByType<LevelNavGraph>(FindObjectsSortMode.None))
        {
            if (graph.Contains(transform.position))
                return graph;
        }

        return null;
    }

    private void OnDestroy()
    {
        UnregisterFromEvents();
    }

    private void RegisterToEvents()
    {
        statHandler.MovementStatsChangedEvent += OnMovementStatsChanged;
    }

    private void UnregisterFromEvents()
    {
        statHandler.MovementStatsChangedEvent -= OnMovementStatsChanged;
    }

    private void OnMovementStatsChanged(MovementStatData movementData)
    {
        curMovementData = movementData;
        BuildProfile();
    }

    /// <summary>Rebuilds the profile from the current movement stats.</summary>
    private void BuildProfile()
    {
        profile = NavAgentProfile.FromHeight(ownCollider != null ? ownCollider.bounds.size.y : 2f);

        if (curMovementData == null)
        {
            profile.CanWalk = false;
            profile.CanLedgeClimb = false;
            profile.CanUseClimbable = false;
            return;
        }

        profile.CanWalk = curMovementData.GroundedMovementValid;
        profile.CanLedgeClimb = curMovementData.LedgeClimbValid;
        profile.HasGroundJump = curMovementData.GroundedJumpValid;
        profile.CanUseClimbable = curMovementData.ClimbValid;
        profile.ClimbJumpOffVelocity = curMovementData.ClimbJumpOffVelocity;

        profile.Airborne = new AirborneEnvelope
        {
            Valid = true,

            LaunchVelocity = curMovementData.JumpVelocity,
            MaxRisingVelocity = curMovementData.MaxAerialRisingVelocity,
            RisingDecceleration = curMovementData.AerialRisingDecceleration,
            GravityRaising = curMovementData.GravityRaising,
            GravityFalling = curMovementData.GravityFalling,
            MaxFallVelocity = curMovementData.MaxFallVelocity,

            LaunchXVelocity = curMovementData.MaxGroundedVelocity,
            MaxAerialXVelocity = curMovementData.MaxAerialXVelocity,
            AerialXAcceleration = curMovementData.AerialXAcceleration,
            AerialXDecceleration = curMovementData.AerialXDecceleration,
        };
    }

    #endregion


    #region Planning

    private bool TryPlan()
    {
        if (Time.time < nextPlanAllowedTime)
            return false;

        nextPlanAllowedTime = Time.time + replanCooldown;

        if (TryFindPathToDestination())
        {
            segmentIndex = 0;
            consecutiveFailures = 0;
            pathLinksVersion = navGraph.Links.Version;
            ResetProgress();

            if (logNavigation)
                Debug.Log($"{name}: planned {path.Count} segments ({path.CountOfType(NavLinkType.LedgeClimb)} ledge climbs, " +
                          $"{path.CountOfType(NavLinkType.Jump)} jumps, {path.CountOfType(NavLinkType.Fall)} falls, " +
                          $"{path.CountOfType(NavLinkType.Climbable)} climbables).", this);

            return true;
        }

        path.Clear();

        if (logNavigation)
            Debug.Log($"{name}: no path from {transform.position} to {destination}. " +
                      $"Height {profile.Height:F2}, walk {profile.CanWalk}, ledge climb {profile.CanLedgeClimb} (limit {profile.LedgeClimbLimit:F2}), " +
                      $"climbable {profile.CanUseClimbable}, " +
                      $"jump {profile.CanJump}, fall {profile.CanFall}, apex {profile.Airborne.ApexHeight:F2}, " +
                      $"reach at level {profile.Airborne.MaxJumpReach(0f):F2}.", this);

        RegisterFailure("no path found");
        return false;
    }

    /// <summary>
    /// A path to the destination. On a climbable the agent is already climbing, a single segment climbs to the
    /// height; otherwise the navigator finds a way onto it.
    /// </summary>
    private bool TryFindPathToDestination()
    {
        if (climbDestinationOwner == null)
            return navGraph.Navigator.TryFindPath(transform.position, destination, profile, path);

        if (!IsClimbingAt(destination.x))
            return navGraph.Navigator.TryFindPathToClimbable(transform.position, climbDestinationOwner, climbDestinationCenterY, profile, path);

        path.Clear();

        float holdFeetY = climbDestinationCenterY - profile.Height * 0.5f;

        path.Segments.Add(new NavSegment
        {
            Type = NavLinkType.Climbable,
            FromPosition = transform.position,
            ToPosition = destination,
            Route = new NavClimbRoute
            {
                X = destination.x,
                Top = float.PositiveInfinity,
                Bottom = float.NegativeInfinity,
                Exit = NavClimbExit.Hold,
                ExitFeetY = holdFeetY,
                ExitSurfaceY = holdFeetY,
            },
        });

        return true;
    }

    private void RegisterFailure(string reason)
    {
        consecutiveFailures++;

        if (consecutiveFailures < maxConsecutiveFailures)
            return;

        givenUp = true;
        Debug.Log($"{name}: NavAgent gave up after {consecutiveFailures} attempts ({reason}).", this);
    }

    private void ClearPath()
    {
        path.Clear();
        segmentIndex = 0;
        phase = TraversalPhase.Approach;
        climbPhase = ClimbPhase.Approach;
        ResetProgress();
    }

    /// <summary>Whether the path can be rebuilt without cutting off a jump, fall or climbable traversal partway.</summary>
    private bool CanReplanNow()
    {
        return phase == TraversalPhase.Approach && climbPhase == ClimbPhase.Approach && IsGrounded() && !IsClimbing;
    }

    #endregion


    #region Following

    private void FollowCurrentSegment()
    {
        NavSegment segment = path[segmentIndex];

        if (IsClimbing && segment.Type != NavLinkType.Climbable)
        {
            intent.Vertical = -1f;
            return;
        }

        switch (segment.Type)
        {
            case NavLinkType.Jump:
                FollowJumpSegment(segment);
                break;

            case NavLinkType.Fall:
                FollowFallSegment(segment);
                break;

            case NavLinkType.Climbable:
                FollowClimbableSegment(segment);
                break;

            default:
                FollowGroundSegment(segment);
                break;
        }
    }

    /// <summary>Holds direction until the end of a walk or climb segment is reached.</summary>
    private void FollowGroundSegment(NavSegment segment)
    {
        if (HasReachedSegmentEnd(segment))
        {
            AdvanceSegment();
            return;
        }

        if (IsStuck())
        {
            RegisterFailure("no progress toward the current segment");
            ClearPath();
            return;
        }

        intent.Horizontal = GroundSteering(segment);
    }

    private float GroundSteering(NavSegment segment)
    {
        // Ledge climbs keep pressing into the ledge until the segment completes.
        if (segment.Type == NavLinkType.LedgeClimb && Mathf.Abs(segment.ToPosition.x - transform.position.x) <= segmentTolerance)
            return Mathf.Sign(segment.ToPosition.x - segment.FromPosition.x);

        return SteerToward(segment.ToPosition.x);
    }

    private bool HasReachedSegmentEnd(NavSegment segment)
    {
        bool isFinalSegment = segmentIndex == path.Count - 1;
        float horizontalTolerance = isFinalSegment ? destinationTolerance : segmentTolerance;

        if (Mathf.Abs(segment.ToPosition.x - transform.position.x) > horizontalTolerance)
            return false;

        return IsOnSegmentSurface(segment);
    }

    /// <summary>Whether the agent's feet are on the segment's destination surface.</summary>
    private bool IsOnSegmentSurface(NavSegment segment)
    {
        return Mathf.Abs(FeetY - navGraph.Grid.SurfaceY(segment.ToNode)) <= verticalTolerance;
    }

    private void AdvanceSegment()
    {
        segmentIndex++;
        phase = TraversalPhase.Approach;
        climbPhase = ClimbPhase.Approach;
        ResetProgress();

        if (segmentIndex >= path.Count)
        {
            ClearPath();
            arrived = true;
        }
    }

    #endregion


    #region Shared Helpers

    private bool IsInHitStun()
    {
        return actionState != null && actionState.CurActionState == ActionState.HitStun;
    }

    private bool IsGrounded()
    {
        return actionState == null || actionState.CurGroundedState == GroundedState.Grounded;
    }

    private bool IsClimbing => movementAction != null && movementAction.CurMovementState == MovementState.Climb;

    /// <summary>Whether the agent is climbing the climbable at the given X.</summary>
    private bool IsClimbingAt(float x) => IsClimbing && Mathf.Abs(CenterX - x) <= OnClimbableTolerance;
    private bool IsLedgeClimbing => movementAction != null && movementAction.CurMovementState == MovementState.LedgeClimb;

    private float FeetY => ownCollider != null ? ownCollider.bounds.min.y : transform.position.y;
    private float CenterX => ownCollider != null ? ownCollider.bounds.center.x : transform.position.x;
    private float CenterY => ownCollider != null ? ownCollider.bounds.center.y : transform.position.y;

    private float SteerToward(float targetX)
    {
        float delta = targetX - transform.position.x;

        if (Mathf.Abs(delta) <= 0.01f)
            return 0f;

        return Mathf.Sign(delta);
    }

    /// <summary>X to steer toward in the air: the end of the following walk segment, or the landing cell if there is none.</summary>
    private float AirborneTargetX(NavSegment segment)
    {
        int next = segmentIndex + 1;

        if (next < path.Count && path[next].Type == NavLinkType.Walk)
            return path[next].ToPosition.x;

        return segment.ToPosition.x;
    }

    #endregion


    #region Jump Execution

    /// <summary>Flies a jump segment through its approach, committed and airborne phases.</summary>
    private void FollowJumpSegment(NavSegment segment)
    {
        bool grounded = IsGrounded();

        if (phase == TraversalPhase.Airborne)
        {
            if (grounded)
            {
                ResolveJumpLanding(segment);
                return;
            }

            // Jump is held for the whole arc.
            intent.HoldJump = true;
            intent.Horizontal = SteerToward(AirborneTargetX(segment));
            return;
        }

        if (!grounded)
        {
            phase = TraversalPhase.Airborne;
            intent.HoldJump = true;
            intent.Horizontal = SteerToward(AirborneTargetX(segment));
            return;
        }

        // Jump squat: hold jump and the run direction.
        if (phase == TraversalPhase.Committed)
        {
            intent.HoldJump = true;
            intent.Horizontal = runningLaunch ? Mathf.Sign(segment.ToPosition.x - segment.FromPosition.x) : 0f;
            return;
        }

        ApproachLaunch(segment);
    }

    /// <summary>Chooses a standing or running launch and approaches the launch point.</summary>
    private void ApproachLaunch(NavSegment segment)
    {
        if (IsStuck())
        {
            RegisterFailure("no progress approaching the launch point");
            ClearPath();
            return;
        }

        float dx = segment.ToPosition.x - segment.FromPosition.x;
        float dy = segment.ToPosition.y - segment.FromPosition.y;
        float directionX = Mathf.Sign(dx);
        float speed = body != null ? Mathf.Abs(body.linearVelocity.x) : 0f;

        runningLaunch = Mathf.Abs(dx) > profile.Airborne.StandingJumpReach(dy) * standingJumpSafety;

        if (runningLaunch)
            RunningApproach(segment, directionX, speed);
        else
            StandingApproach(segment, directionX, speed);
    }

    /// <summary>Runs at the launch point, pressing jump early by the distance covered during jump squat.</summary>
    private void RunningApproach(NavSegment segment, float directionX, float speed)
    {
        float lead = speed * curMovementData.JumpSquatDuration;

        if (Mathf.Abs(segment.FromPosition.x - transform.position.x) <= lead + launchTolerance)
        {
            Commit(directionX);
            return;
        }

        intent.Horizontal = directionX;
    }

    /// <summary>
    /// Moves toward the launch point without turning back, coasts to a stop, then jumps. Stopping
    /// past the launch point on the landing side is accepted.
    /// </summary>
    private void StandingApproach(NavSegment segment, float directionX, float speed)
    {
        // Remaining distance to the launch point along the jump direction.
        float ahead = (segment.FromPosition.x - transform.position.x) * directionX;

        if (ahead > launchTolerance)
        {
            if (ahead > StoppingDistance(speed) + launchTolerance)
            {
                intent.Horizontal = directionX;
                return;
            }

            // Coasting.
            if (speed > standingSpeedThreshold)
                return;

            // Stopped short: creep forward.
            intent.Horizontal = directionX;
            return;
        }

        if (speed > standingSpeedThreshold)
            return;

        Commit(0f);
    }

    /// <summary>Distance to coast to a stop from a given ground speed.</summary>
    private float StoppingDistance(float speed)
    {
        float decceleration = curMovementData.GroundedDecceleration;

        if (decceleration <= 0f)
            return 0f;

        return (speed * speed) / (2f * decceleration);
    }

    private void Commit(float directionX)
    {
        phase = TraversalPhase.Committed;
        intent.HoldJump = true;
        intent.Horizontal = directionX;
        ResetProgress();
    }

    /// <summary>Advances when the jump landed on target, otherwise re-plans.</summary>
    private void ResolveJumpLanding(NavSegment segment)
    {
        phase = TraversalPhase.Approach;

        if (LandedPastJumpTarget(segment))
        {
            AdvanceSegment();
            return;
        }

        RegisterFailure("landed short of the jump target");
        ClearPath();
    }

    /// <summary>Whether the agent is on the landing surface at or past the landing cell.</summary>
    private bool LandedPastJumpTarget(NavSegment segment)
    {
        if (!IsOnSegmentSurface(segment))
            return false;

        float jumpDirection = Mathf.Sign(segment.ToPosition.x - segment.FromPosition.x);
        float pastLanding = (transform.position.x - segment.ToPosition.x) * jumpDirection;

        return pastLanding >= -segmentTolerance;
    }

    #endregion


    #region Fall Execution

    /// <summary>Walks off the ledge, holds outward until below it, then steers toward the next waypoint.</summary>
    private void FollowFallSegment(NavSegment segment)
    {
        float fallDirection = Mathf.Sign(segment.ToPosition.x - segment.FromPosition.x);

        if (phase == TraversalPhase.Airborne)
        {
            if (IsGrounded())
            {
                ResolveFallLanding(segment);
                return;
            }

            intent.Horizontal = IsBelowLedge(segment) ? SteerToward(AirborneTargetX(segment)) : fallDirection;
            return;
        }

        if (!IsGrounded())
        {
            phase = TraversalPhase.Airborne;
            intent.Horizontal = fallDirection;
            return;
        }

        if (IsStuck())
        {
            RegisterFailure("no progress walking off the ledge");
            ClearPath();
            return;
        }

        intent.Horizontal = fallDirection;
    }

    /// <summary>Whether the agent's feet are below the ledge it left.</summary>
    private bool IsBelowLedge(NavSegment segment)
    {
        return FeetY < navGraph.Grid.SurfaceY(segment.FromNode) - navGraph.Grid.Spacing;
    }

    /// <summary>Advances when the agent landed on the expected surface, otherwise re-plans.</summary>
    private void ResolveFallLanding(NavSegment segment)
    {
        phase = TraversalPhase.Approach;

        if (IsOnSegmentSurface(segment))
        {
            AdvanceSegment();
            return;
        }

        RegisterFailure("fell somewhere other than the fall target");
        ClearPath();
    }

    #endregion


    #region Climbable Execution

    /// <summary>Gets onto the climbable, climbs to where the route gets off, then gets off onto the landing.</summary>
    private void FollowClimbableSegment(NavSegment segment)
    {
        NavClimbRoute route = segment.Route;

        if (route == null)
        {
            RegisterFailure("climbable segment without a route");
            ClearPath();
            return;
        }

        switch (climbPhase)
        {
            case ClimbPhase.Approach:
                ApproachClimbable(segment, route);
                break;

            case ClimbPhase.Airborne:
                FlyOntoClimbable(route);
                break;

            case ClimbPhase.Climbing:
                ClimbToExit(segment, route);
                break;

            default:
                ExitClimbable(segment, route);
                break;
        }
    }

    /// <summary>
    /// Bottom: moves under the climbable holding up. Top: walks toward it holding down. Jump: approaches the
    /// launch point and jumps holding up. Moves on to climbing once the agent is on the climbable.
    /// </summary>
    private void ApproachClimbable(NavSegment segment, NavClimbRoute route)
    {
        if (IsClimbing)
        {
            if (IsClimbingAt(route.X))
            {
                BeginClimbingPhase(segment, route);
                return;
            }

            // On a different climbable: climbs down off it first.
            intent.Vertical = -1f;
            return;
        }

        if (route.Entry == NavClimbEntry.Jump && !IsGrounded())
        {
            climbPhase = ClimbPhase.Airborne;
            FlyOntoClimbable(route);
            return;
        }

        if (phase != TraversalPhase.Committed && IsStuck())
        {
            RegisterFailure("no progress approaching a climbable");
            ClearPath();
            return;
        }

        switch (route.Entry)
        {
            case NavClimbEntry.Bottom:
            {
                float offset = route.X - CenterX;

                intent.Vertical = 1f;
                intent.Horizontal = Mathf.Abs(offset) > ClimbableAlignTolerance ? Mathf.Sign(offset) : 0f;
                break;
            }

            case NavClimbEntry.Top:
                intent.Vertical = -1f;
                intent.Horizontal = SteerToward(route.X);
                break;

            default:
                ApproachClimbableJump(segment, route);
                break;
        }
    }

    /// <summary>Approaches the launch point, then jumps toward the climbable holding up.</summary>
    private void ApproachClimbableJump(NavSegment segment, NavClimbRoute route)
    {
        intent.Vertical = 1f;

        if (phase == TraversalPhase.Committed)
        {
            intent.HoldJump = true;
            intent.Horizontal = runningLaunch ? Mathf.Sign(route.X - segment.FromPosition.x) : 0f;
            return;
        }

        NavSegment launch = segment;
        launch.ToPosition = new Vector3(route.X, route.JumpGrabFeetY(profile.Height) + navGraph.Grid.Spacing * 0.5f, 0f);

        ApproachLaunch(launch);
        intent.Vertical = 1f;
    }

    /// <summary>Holds jump and up while steering to the climbable. Landing without grabbing it fails the segment.</summary>
    private void FlyOntoClimbable(NavClimbRoute route)
    {
        if (IsClimbing)
        {
            phase = TraversalPhase.Approach;
            climbPhase = ClimbPhase.Climbing;
            ResetProgress();
            return;
        }

        if (IsGrounded())
        {
            RegisterFailure("missed the climbable");
            ClearPath();
            return;
        }

        intent.HoldJump = true;
        intent.Vertical = 1f;
        intent.Horizontal = SteerToward(route.X);
    }

    private void BeginClimbingPhase(NavSegment segment, NavClimbRoute route)
    {
        phase = TraversalPhase.Approach;
        climbPhase = ClimbPhase.Climbing;
        ResetProgress();
        ClimbToExit(segment, route);
    }

    /// <summary>
    /// Bottom: climbs down until it lets go. Hop: climbs to the hop height, then jumps toward the landing.
    /// Top: climbs to the mount height, then holds toward the surface beside it. Hold: climbs to the height
    /// and arrives.
    /// </summary>
    private void ClimbToExit(NavSegment segment, NavClimbRoute route)
    {
        if (!IsClimbing)
        {
            if (route.Exit == NavClimbExit.Bottom)
            {
                climbPhase = ClimbPhase.Exiting;
                ExitClimbable(segment, route);
                return;
            }

            RegisterFailure("left the climbable before its exit");
            ClearPath();
            return;
        }

        if (IsStuck())
        {
            RegisterFailure("no progress along a climbable");
            ClearPath();
            return;
        }

        if (route.Exit == NavClimbExit.Bottom)
        {
            intent.Vertical = -1f;
            return;
        }

        float targetY = route.Exit == NavClimbExit.Top
            ? route.TopExitCenterY(profile.Height)
            : route.HopExitCenterY(profile.Height);

        float offset = targetY - CenterY;

        if (Mathf.Abs(offset) > ClimbHeightTolerance)
        {
            intent.Vertical = Mathf.Sign(offset);
            return;
        }

        if (route.Exit == NavClimbExit.Hold)
        {
            AdvanceSegment();
            return;
        }

        climbPhase = ClimbPhase.Exiting;
        ResetProgress();
        ExitClimbable(segment, route);
    }

    /// <summary>Gets off the climbable the way the route says, then advances once on the landing surface.</summary>
    private void ExitClimbable(NavSegment segment, NavClimbRoute route)
    {
        if (IsClimbing)
        {
            if (IsStuck())
            {
                RegisterFailure("could not get off the climbable");
                ClearPath();
                return;
            }

            switch (route.Exit)
            {
                case NavClimbExit.Hop:
                    intent.HoldJump = true;
                    intent.Horizontal = route.ExitDirection;
                    break;

                case NavClimbExit.Top:
                    intent.Horizontal = route.ExitDirection;
                    break;

                default:
                    intent.Vertical = -1f;
                    break;
            }

            return;
        }

        if (IsLedgeClimbing)
            return;

        if (!IsGrounded())
        {
            intent.HoldJump = route.Exit == NavClimbExit.Hop;
            intent.Horizontal = route.Exit == NavClimbExit.Top ? route.ExitDirection : SteerToward(AirborneTargetX(segment));
            return;
        }

        if (IsOnSegmentSurface(segment))
        {
            AdvanceSegment();
            return;
        }

        RegisterFailure("got off the climbable somewhere other than its exit");
        ClearPath();
    }

    #endregion


    #region Stuck Detection

    private bool IsStuck()
    {
        if ((transform.position - lastProgressPosition).sqrMagnitude > stuckProgressThreshold * stuckProgressThreshold)
        {
            ResetProgress();
            return false;
        }

        return Time.time - lastProgressTime > stuckTimeout;
    }

    private void ResetProgress()
    {
        lastProgressTime = Time.time;
        lastProgressPosition = transform.position;
    }

    #endregion


    #region Gizmos

    private void OnDrawGizmosSelected()
    {
        DrawEnvelope();
        DrawPath();
    }

    private void DrawPath()
    {
        if (!drawPath || !path.IsValid)
            return;

        for (int i = 0; i < path.Count; i++)
        {
            NavSegment segment = path[i];

            Gizmos.color = NavLinkColors.For(segment.Type);
            Gizmos.DrawLine(segment.FromPosition, segment.ToPosition);

            if (i == segmentIndex)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawWireSphere(segment.ToPosition, 0.3f);
            }
        }

        if (hasDestination)
        {
            Gizmos.color = givenUp ? Color.red : Color.green;
            Gizmos.DrawWireSphere(destination, 0.35f);
        }
    }

    /// <summary>Draws the reachable jump boundary from the agent's position, with the apex marked in white.</summary>
    private void DrawEnvelope()
    {
        if (!drawJumpEnvelope || !profile.CanJump)
            return;

        Vector3 feet = new Vector3(transform.position.x, FeetY, 0f);

        const int steps = 24;
        float apex = profile.Airborne.ApexHeight;
        float top = apex - 0.25f;
        float bottom = -Mathf.Abs(envelopeDropDepth);

        Vector3 previousRight = Vector3.zero;
        Vector3 previousLeft = Vector3.zero;

        for (int i = 0; i <= steps; i++)
        {
            float dy = Mathf.Lerp(bottom, top, i / (float)steps);
            float reach = profile.Airborne.MaxJumpReach(dy);

            Vector3 right = feet + new Vector3(reach, dy, 0f);
            Vector3 left = feet + new Vector3(-reach, dy, 0f);

            if (i > 0)
            {
                Gizmos.color = NavLinkColors.For(NavLinkType.Jump);
                Gizmos.DrawLine(previousRight, right);
                Gizmos.DrawLine(previousLeft, left);
            }

            previousRight = right;
            previousLeft = left;
        }

        // Standing jump reach at launch height.
        float standing = profile.Airborne.StandingJumpReach(0f);
        Gizmos.color = new Color(1f, 0.85f, 0.2f);
        Gizmos.DrawLine(feet, feet + new Vector3(standing, 0f, 0f));
        Gizmos.DrawLine(feet, feet + new Vector3(-standing, 0f, 0f));

        Gizmos.color = Color.white;
        Gizmos.DrawLine(feet + new Vector3(-0.4f, apex, 0f), feet + new Vector3(0.4f, apex, 0f));
    }

    #endregion
}
