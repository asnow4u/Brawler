using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shoots the player with a bow once engaged, using a rope gun to reach height. A shot is clear when the
/// arrow's flight reaches the player inside the bow's assist angle without passing through the
/// environment or another scene object.
///
/// Prefers shooting from climbables. Its plan, refreshed on an interval, is in order: an existing
/// climbable it can reach with a clear shot height, a rope it already fired, a spot under an environment
/// underside where a fired rope would give one, a spot under a climbable ledge whose platform it cannot
/// reach but would give a clear shot, a ground spot with a clear shot (above the player first), and
/// otherwise keeping its distance. It shoots from the ground only while its plan is not a climbable.
/// Getting onto and moving along climbables is done through navigation.
///
/// After each shot it relocates before shooting again: on a climbable it climbs to another clear shot
/// height nearby, higher first; on ground above the player it steps to another nearby spot with a clear
/// shot, away from the player first; otherwise it follows its plan to somewhere at least a set distance
/// away. Weapon swaps and rope firing wait for action recovery.
/// </summary>
internal class ArcherEnemy : Enemy
{
    private enum Plan { None, Climbable, WaitForRope, FireRope, GroundSpot, KeepDistance }
    private enum Relocation { None, ClimbHeight, GroundSpot, Big }

    private struct GroundCandidate
    {
        public float X;
        public float SurfaceY;
        public float Score;
    }

    [Header("Shot")]
    [Tooltip("Radius of the arrow used to check its flight for obstructions, in world units.")]
    [SerializeField] private float arrowClearanceRadius = 0.15f;
    [Tooltip("Number of segments the arrow's flight is checked in.")]
    [SerializeField] private int flightCheckSegments = 16;

    [Header("Planning")]
    [Tooltip("Time between plan refreshes, in seconds.")]
    [SerializeField] private float planInterval = 0.5f;
    [Tooltip("Distance between sampled spots along the ground, in world units.")]
    [SerializeField] private float spotSampleSpacing = 0.5f;
    [Tooltip("Distance from a spot to each side that must also be ground, in world units.")]
    [SerializeField] private float spotEdgeInset = 0.5f;
    [Tooltip("Horizontal distance from the enemy searched for ground spots, in world units.")]
    [SerializeField] private float spotSearchRadius = 10f;
    [Tooltip("Vertical distance above and below the enemy searched for ground spots, in world units.")]
    [SerializeField] private float spotSearchHeight = 8f;
    [Tooltip("Most ground spots checked for a route per search.")]
    [SerializeField] private int maxReachChecks = 6;
    [Tooltip("Height of a ground spot above the player's feet that counts as above the player, in world units.")]
    [SerializeField] private float aboveThreshold = 1f;

    [Header("Approach")]
    [Tooltip("Horizontal distance from a rope firing spot within which the enemy steers straight to it, in world units.")]
    [SerializeField] private float finalApproachRange = 1.5f;
    [Tooltip("Largest speed toward a target while steering straight to it, in world units per second.")]
    [SerializeField] private float finalApproachSpeed = 4f;
    [Tooltip("Horizontal distance from the rope firing spot at which the rope is fired, in world units.")]
    [SerializeField] private float ropeFireTolerance = 0.3f;

    [Header("Climbable")]
    [Tooltip("Distance between sampled heights along a climbable, in world units.")]
    [SerializeField] private float ropeHeightStep = 0.25f;
    [Tooltip("Height of the enemy's feet above a climbable's bottom below which a height is not used, in world units.")]
    [SerializeField] private float minRopeClimbHeight = 0.5f;

    [Header("Rope")]
    [Tooltip("Largest distance above the enemy's head searched for an environment underside or ledge to fire a rope at, in world units.")]
    [SerializeField] private float maxRopeCeilingHeight = 12f;
    [Tooltip("Largest angle in degrees between a surface normal and straight down that a fired rope anchors to.")]
    [Range(0f, 90f)]
    [SerializeField] private float ropeAnchorNormalTolerance = 20f;
    [Tooltip("How long the enemy waits for a fired rope to appear before planning again, in seconds.")]
    [SerializeField] private float ropeWaitDuration = 2.5f;
    [Tooltip("Climbables and rope firing spots closer than this horizontally to the player are not used, in world units.")]
    [SerializeField] private float ropePlayerClearance = 4f;
    [Tooltip("Distance outward from a ledge's lip at which a rope is fired up to it, in world units.")]
    [SerializeField] private float ledgeRopeFireOffset = 0.3f;
    [Tooltip("Distance in from a ledge's lip at which its platform is checked for a clear shot and a route, in world units.")]
    [SerializeField] private float ledgePlatformInset = 1f;

    [Header("Relocation")]
    [Tooltip("Smallest distance moved by a small relocation, in world units.")]
    [SerializeField] private float smallMoveMin = 0.75f;
    [Tooltip("Largest distance moved by a small relocation, in world units.")]
    [SerializeField] private float smallMoveMax = 2.5f;
    [Tooltip("Smallest horizontal distance from where it shot that a big relocation shoots from again, in world units.")]
    [SerializeField] private float bigMoveMinDistance = 3f;
    [Tooltip("Horizontal distance from a small relocation's ground spot that counts as reaching it, in world units.")]
    [SerializeField] private float groundArriveTolerance = 0.3f;
    [Tooltip("Longest a relocation lasts before the enemy acts normally again, in seconds.")]
    [SerializeField] private float relocateTimeout = 3f;

    [Header("Spacing")]
    [Tooltip("Horizontal distance kept from the player when there is nowhere to shoot from, in world units.")]
    [SerializeField] private float preferredDistance = 7f;
    [Tooltip("Horizontal distance from the preferred spot that counts as reaching it, in world units.")]
    [SerializeField] private float preferredDistanceTolerance = 1f;

    private const float ShotStartTimeout = 0.5f;
    private const float NotAbovePenalty = 1000f;

    private IStats stats;
    private GameObject weaponRoot;

    private int shotBlockingMask;
    private int environmentMask;
    private readonly RaycastHit[] shotHits = new RaycastHit[8];
    private readonly RaycastHit[] surfaceHits = new RaycastHit[8];
    private readonly List<GroundCandidate> groundCandidates = new List<GroundCandidate>();
    private readonly List<Climbable> climbableCandidates = new List<Climbable>();
    private readonly List<ClimbableEdge> ledgeCandidates = new List<ClimbableEdge>();

    private Trajectory bowTrajectory;

    private Plan plan = Plan.None;
    private float nextPlanTime;
    private Vector3 planSpot;
    private Climbable planClimbable;
    private float planClimbableY;

    private float ropeFireTime;
    private bool ropePending;

    private Climbable climbTargetOf;
    private bool hasClimbTargetY;
    private float climbTargetY;
    private float nextClimbHeightTime;

    private bool shotPressed;
    private bool shotStarted;
    private float shotPressTime;

    private Relocation relocation = Relocation.None;
    private float relocationEndTime;
    private float relocationTargetY;
    private Vector3 relocationSpot;
    private Vector3 bigMoveFrom;

    private bool IsRopeGunEquipped => RangedSpawnPrefab != null && RangedSpawnPrefab.GetComponent<RopeProjectile>() != null;
    private bool IsBowEquipped => HasRangedWeaponEquipped && !IsRopeGunEquipped;
    private bool IsClimbablePlan => plan == Plan.Climbable || plan == Plan.WaitForRope || plan == Plan.FireRope;



    #region Initialize

    protected override void Awake()
    {
        base.Awake();


        stats = GetComponent<IStats>();
        if (stats != null)
            stats.AttackStatsChangedEvent += OnAttackStatsChanged;

        shotBlockingMask = LayerMask.GetMask("Environment", "SceneObject");
        environmentMask = LayerMask.GetMask("Environment");
    }

    protected override void OnDestroy()
    {
        if (stats != null)
            stats.AttackStatsChangedEvent -= OnAttackStatsChanged;

        base.OnDestroy();
    }

    /// <summary>Records the equipped weapon's root.</summary>
    private void OnAttackStatsChanged(AttackStatData attackStats)
    {
        weaponRoot = attackStats?.WeaponRootGameObject;
    }

    #endregion


    #region Behavior

    /// <summary>
    /// Drops any relocation while not engaged or alerted, and climbs down a climbable unless navigation is
    /// moving it along one, then runs the brain.
    /// </summary>
    protected override void Think()
    {
        if (!DebugInputActive && !IsAware)
        {
            EndRelocation();
            shotPressed = false;

            if (IsClimbing && !IsNavigatingClimbable)
                HoldVertical(-1f);
        }

        base.Think();
    }

    protected override void OnHitStunStarted()
    {
        EndRelocation();
        shotPressed = false;
    }

    protected override void HandleEngaged(Vector3 playerCenter)
    {
        UpdateBowTrajectory();

        if (IsAttacking)
        {
            StopMoving();

            if (shotPressed)
                shotStarted = true;

            return;
        }

        UpdateShot(playerCenter);

        if (FollowRelocation(playerCenter))
            return;

        if (IsClimbing)
        {
            EngageFromClimbable(playerCenter);
            return;
        }

        RefreshPlanIfDue(playerCenter);

        if (!IsClimbablePlan && IsBowEquipped && IsGrounded && HasClearShot(Bounds.center, playerCenter, false))
        {
            StopMoving();
            Shoot(playerCenter);
            return;
        }

        FollowPlan(playerCenter);
    }

    /// <summary>
    /// Works toward a clear shot without shooting: on a climbable climbs to a clear shot height, otherwise
    /// follows its plan.
    /// </summary>
    protected override void HandleAlerted(Vector3 playerPosition)
    {
        UpdateBowTrajectory();

        if (IsAttacking)
        {
            StopMoving();
            return;
        }

        if (IsClimbing)
        {
            ClimbToShotHeight(playerPosition);
            return;
        }

        RefreshPlanIfDue(playerPosition);
        FollowPlan(playerPosition);
    }

    /// <summary>Relocates while waiting out action recovery, otherwise holds still facing the player.</summary>
    protected override void HandleRecovering(Vector3 playerCenter)
    {
        UpdateBowTrajectory();
        UpdateShot(playerCenter);

        if (FollowRelocation(playerCenter))
            return;

        base.HandleRecovering(playerCenter);
    }

    private void UpdateBowTrajectory()
    {
        if (IsBowEquipped)
            bowTrajectory = RangedTrajectory;
    }

    private void Shoot(Vector3 playerCenter)
    {
        PressAttack(playerCenter.x >= Bounds.center.x ? Vector2.right : Vector2.left);

        shotPressed = true;
        shotStarted = false;
        shotPressTime = Time.time;
    }

    /// <summary>Starts a relocation once a pressed shot has started and ended. Drops a press that never started.</summary>
    private void UpdateShot(Vector3 playerCenter)
    {
        if (!shotPressed)
            return;

        if (shotStarted)
        {
            shotPressed = false;
            shotStarted = false;
            BeginRelocation(playerCenter);
            return;
        }

        if (Time.time > shotPressTime + ShotStartTimeout)
            shotPressed = false;
    }

    /// <summary>Swaps to the bow when it is not equipped and action recovery allows. True when the bow is equipped.</summary>
    private bool EnsureBow()
    {
        if (IsBowEquipped)
            return true;

        if (IsRecovered)
            RequestWeaponSwap();

        return false;
    }

    #endregion


    #region Relocation

    /// <summary>
    /// Picks the relocation after a shot: a nearby height on a climbable, a nearby ground spot when above
    /// the player, otherwise a big move. On ground above the player with no nearby spot it makes a big move.
    /// </summary>
    private void BeginRelocation(Vector3 playerCenter)
    {
        relocationEndTime = Time.time + relocateTimeout;

        if (IsClimbing)
        {
            Climbable climbable = CurrentClimbable;

            if (climbable != null &&
                TryFindShotHeight(climbable.X, climbable.Top, climbable.Bottom, playerCenter, Bounds.center.y, smallMoveMin, smallMoveMax, true, out relocationTargetY))
            {
                relocation = Relocation.ClimbHeight;
                return;
            }

            relocation = Relocation.None;
            return;
        }

        if (IsGrounded && Bounds.min.y > PlayerFeetY + aboveThreshold && TryFindSmallGroundSpot(playerCenter, out relocationSpot))
        {
            relocation = Relocation.GroundSpot;
            return;
        }

        relocation = Relocation.Big;
        bigMoveFrom = Bounds.center;
        nextPlanTime = 0f;
    }

    private void EndRelocation()
    {
        relocation = Relocation.None;
    }

    /// <summary>Moves toward the relocation target. True while still relocating.</summary>
    private bool FollowRelocation(Vector3 playerCenter)
    {
        if (relocation == Relocation.None)
            return false;

        if (Time.time > relocationEndTime)
        {
            EndRelocation();
            return false;
        }

        switch (relocation)
        {
            case Relocation.ClimbHeight:
                return FollowClimbHeightRelocation();

            case Relocation.GroundSpot:
                return FollowGroundSpotRelocation();

            default:
                return FollowBigRelocation(playerCenter);
        }
    }

    /// <summary>Climbs to the relocation height on the climbable it is on. Ends once there or when off it.</summary>
    private bool FollowClimbHeightRelocation()
    {
        Climbable climbable = CurrentClimbable;

        if (climbable == null || MoveToClimbable(climbable, relocationTargetY))
        {
            EndRelocation();
            return false;
        }

        return true;
    }

    private bool FollowGroundSpotRelocation()
    {
        StopMoving();

        if (!IsGrounded || IsNear(relocationSpot, groundArriveTolerance))
        {
            EndRelocation();
            return false;
        }

        SteerSlowlyToward(relocationSpot);
        return true;
    }

    /// <summary>
    /// Follows the plan, which avoids shooting from near where it shot. Ends once it reaches a climbable's
    /// shot height, or stands on the ground far enough away with a clear shot.
    /// </summary>
    private bool FollowBigRelocation(Vector3 playerCenter)
    {
        if (IsClimbing)
        {
            if (ClimbToShotHeight(playerCenter))
            {
                EndRelocation();
                return false;
            }

            return true;
        }

        if (IsGrounded && !IsExcluded(Bounds.center) && HasClearShot(Bounds.center, playerCenter, false))
        {
            EndRelocation();
            return false;
        }

        RefreshPlanIfDue(playerCenter);
        FollowPlan(playerCenter);
        return true;
    }

    /// <summary>Whether a position is too close to where a big relocation started to shoot from.</summary>
    private bool IsExcluded(Vector3 center)
    {
        return relocation == Relocation.Big &&
               Mathf.Abs(center.x - bigMoveFrom.x) < bigMoveMinDistance &&
               Mathf.Abs(center.y - bigMoveFrom.y) < aboveThreshold;
    }

    #endregion


    #region Climbable

    /// <summary>
    /// Shoots when the shot is clear from the current height. Otherwise climbs toward the nearest clear
    /// shot height, or climbs down when the climbable has none.
    /// </summary>
    private void EngageFromClimbable(Vector3 playerCenter)
    {
        if (CurrentClimbable == null)
        {
            StopMoving();
            HoldVertical(-1f);
            return;
        }

        if (!EnsureBow())
        {
            StopMoving();
            return;
        }

        if (HasClearShot(Bounds.center, playerCenter, true))
        {
            StopMoving();
            Shoot(playerCenter);
            return;
        }

        ClimbToShotHeight(playerCenter);
    }

    /// <summary>
    /// Climbs toward the clear shot height on the climbable it is on nearest the current height, or down when
    /// there is none. True once at that height.
    /// </summary>
    private bool ClimbToShotHeight(Vector3 playerCenter)
    {
        Climbable climbable = CurrentClimbable;

        if (climbable == null)
        {
            StopMoving();
            HoldVertical(-1f);
            return false;
        }

        if (Time.time >= nextClimbHeightTime || climbTargetOf != climbable)
        {
            nextClimbHeightTime = Time.time + planInterval;
            climbTargetOf = climbable;
            hasClimbTargetY = TryFindShotHeight(climbable.X, climbable.Top, climbable.Bottom, playerCenter, Bounds.center.y, 0f, float.PositiveInfinity, false, out climbTargetY);
        }

        if (!hasClimbTargetY)
        {
            StopMoving();
            HoldVertical(-1f);
            return false;
        }

        return MoveToClimbable(climbable, climbTargetY);
    }

    /// <summary>
    /// The center height along a climbable with a clear shot at the player, nearest the preferred height and
    /// between the minimum and maximum distance from it. With prefer higher, heights above the preferred
    /// height are taken first. Heights run from the minimum climb height above the bottom to where the
    /// enemy's top meets the top.
    /// </summary>
    private bool TryFindShotHeight(float climbableX, float climbableTop, float climbableBottom, Vector3 playerCenter,
                                   float preferredY, float minOffset, float maxOffset, bool preferHigher, out float centerY)
    {
        centerY = 0f;

        float halfHeight = Bounds.extents.y;
        float minY = climbableBottom + minRopeClimbHeight + halfHeight;
        float maxY = climbableTop - halfHeight;
        float step = Mathf.Max(0.05f, ropeHeightStep);

        bool found = false;
        float bestScore = float.PositiveInfinity;

        for (float y = minY; y <= maxY; y += step)
        {
            float offset = y - preferredY;
            float distance = Mathf.Abs(offset);

            if (distance < minOffset || distance > maxOffset)
                continue;

            float score = distance + (preferHigher && offset < 0f ? NotAbovePenalty : 0f);

            if (score >= bestScore)
                continue;

            if (!HasClearShot(new Vector3(climbableX, y, 0f), playerCenter, true))
                continue;

            bestScore = score;
            centerY = y;
            found = true;
        }

        return found;
    }

    #endregion


    #region Plan

    private void RefreshPlanIfDue(Vector3 playerCenter)
    {
        if (Time.time < nextPlanTime && plan != Plan.None)
            return;

        nextPlanTime = Time.time + planInterval;
        RefreshPlan(playerCenter);
    }

    /// <summary>
    /// Picks the nearest reachable climbable with a clear shot height, then waits on a rope already fired,
    /// then the nearest spot under an underside to fire a new rope from, then a spot under a ledge to fire
    /// one onto, then a ground spot with a clear shot, and otherwise keeps its distance.
    /// </summary>
    private void RefreshPlan(Vector3 playerCenter)
    {
        if (TryFindExistingClimbable(playerCenter, out planClimbable, out planClimbableY))
        {
            plan = Plan.Climbable;
            ropePending = false;
            return;
        }

        if (ropePending && Time.time < ropeFireTime + ropeWaitDuration)
        {
            plan = Plan.WaitForRope;
            return;
        }

        ropePending = false;

        if (TryFindRopeFireSpot(playerCenter, out planSpot) || TryFindLedgeRopeFireSpot(playerCenter, out planSpot))
        {
            plan = Plan.FireRope;
            return;
        }

        if (TryFindGroundSpot(playerCenter, out planSpot))
        {
            plan = Plan.GroundSpot;
            return;
        }

        plan = Plan.KeepDistance;
    }

    private void FollowPlan(Vector3 playerCenter)
    {
        switch (plan)
        {
            case Plan.GroundSpot:
                EnsureBow();
                MoveTo(planSpot);
                break;

            case Plan.Climbable:
                if (planClimbable == null)
                {
                    plan = Plan.None;
                    StopMoving();
                    break;
                }

                if (EnsureBow())
                    MoveToClimbable(planClimbable, planClimbableY);
                else
                    StopMoving();
                break;

            case Plan.FireRope:
                FollowFireRope();
                break;

            case Plan.WaitForRope:
                StopMoving();
                if (!IsFacing(playerCenter))
                    FaceToward(playerCenter);
                break;

            default:
                KeepDistance(playerCenter);
                break;
        }
    }

    /// <summary>
    /// Swaps to the rope gun, walks to the firing spot, steers onto it and fires the rope straight up
    /// once action recovery allows. Then waits for the rope to appear.
    /// </summary>
    private void FollowFireRope()
    {
        if (!IsRopeGunEquipped)
        {
            if (IsRecovered)
                RequestWeaponSwap();

            MoveTo(planSpot);
            return;
        }

        if (!IsGrounded || !IsNear(planSpot, finalApproachRange))
        {
            MoveTo(planSpot);
            return;
        }

        StopMoving();

        if (!IsNear(planSpot, ropeFireTolerance))
        {
            SteerSlowlyToward(planSpot);
            return;
        }

        if (!IsRecovered)
            return;

        PressAttack(Vector2.up);

        ropePending = true;
        ropeFireTime = Time.time;
        plan = Plan.WaitForRope;
    }

    /// <summary>
    /// Walks to the spot the preferred distance from the player on the enemy's side, facing the player
    /// once there.
    /// </summary>
    private void KeepDistance(Vector3 playerCenter)
    {
        EnsureBow();

        float side = Bounds.center.x >= playerCenter.x ? 1f : -1f;
        Vector3 spot = new Vector3(playerCenter.x + side * preferredDistance, PlayerFeetY + 0.1f, 0f);

        if (IsNear(spot, preferredDistanceTolerance))
        {
            StopMoving();

            if (!IsFacing(playerCenter))
                FaceToward(playerCenter);

            return;
        }

        MoveTo(spot);
    }

    private bool IsNear(Vector3 position, float range)
    {
        return Mathf.Abs(position.x - Bounds.center.x) <= range;
    }

    /// <summary>Holds input toward the target while slower than the final approach speed toward it, otherwise coasts.</summary>
    private void SteerSlowlyToward(Vector3 target)
    {
        float direction = Mathf.Sign(target.x - Bounds.center.x);

        if (rb.linearVelocity.x * direction < finalApproachSpeed)
            FaceToward(target);
    }

    #endregion


    #region Spot Search

    /// <summary>
    /// The best reachable ground spot within the search area with a clear shot at the player: spots above
    /// the player first, then by distance from the enemy. Skips spots excluded by a big relocation.
    /// </summary>
    private bool TryFindGroundSpot(Vector3 playerCenter, out Vector3 spot)
    {
        Vector3 center = Bounds.center;

        CollectSurfaces(center.x - spotSearchRadius, center.x + spotSearchRadius, center.y + spotSearchHeight, center.y - spotSearchHeight);

        for (int i = 0; i < groundCandidates.Count; i++)
        {
            GroundCandidate candidate = groundCandidates[i];
            bool above = candidate.SurfaceY > PlayerFeetY + aboveThreshold;

            candidate.Score = Mathf.Abs(candidate.X - center.x) + Mathf.Abs(candidate.SurfaceY - Bounds.min.y) + (above ? 0f : NotAbovePenalty);
            groundCandidates[i] = candidate;
        }

        return TryPickGroundSpot(playerCenter, true, out spot);
    }

    /// <summary>
    /// A reachable spot on the ground the enemy stands on, between the small move distances from it, with
    /// a clear shot at the player: spots away from the player first, then nearest.
    /// </summary>
    private bool TryFindSmallGroundSpot(Vector3 playerCenter, out Vector3 spot)
    {
        Vector3 center = Bounds.center;
        float feetY = Bounds.min.y;
        float awaySide = center.x >= playerCenter.x ? 1f : -1f;

        CollectSurfaces(center.x - smallMoveMax, center.x + smallMoveMax, feetY + 0.5f, feetY - 0.5f);

        for (int i = groundCandidates.Count - 1; i >= 0; i--)
        {
            GroundCandidate candidate = groundCandidates[i];
            float offsetX = candidate.X - center.x;
            float distance = Mathf.Abs(offsetX);

            if (Mathf.Abs(candidate.SurfaceY - feetY) > 0.3f || distance < smallMoveMin || distance > smallMoveMax)
            {
                groundCandidates.RemoveAt(i);
                continue;
            }

            candidate.Score = distance + (Mathf.Sign(offsetX) == awaySide ? 0f : NotAbovePenalty);
            groundCandidates[i] = candidate;
        }

        return TryPickGroundSpot(playerCenter, false, out spot);
    }

    /// <summary>The lowest scored candidate with a clear shot and a route, checking at most the reach check limit for routes.</summary>
    private bool TryPickGroundSpot(Vector3 playerCenter, bool applyExclusion, out Vector3 spot)
    {
        spot = Vector3.zero;

        groundCandidates.Sort((a, b) => a.Score.CompareTo(b.Score));

        float centerHeight = Bounds.center.y - Bounds.min.y;
        int reachChecks = 0;

        foreach (GroundCandidate candidate in groundCandidates)
        {
            Vector3 candidateCenter = new Vector3(candidate.X, candidate.SurfaceY + centerHeight, 0f);

            if (applyExclusion && IsExcluded(candidateCenter))
                continue;

            if (!HasClearShot(candidateCenter, playerCenter, false))
                continue;

            if (reachChecks >= maxReachChecks)
                return false;

            reachChecks++;

            Vector3 candidateFoot = new Vector3(candidate.X, candidate.SurfaceY + 0.1f, 0f);

            if (!CanReachPosition(candidateFoot))
                continue;

            spot = candidateFoot;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Fills the ground candidates with every upward facing environment surface between the X range and
    /// heights, sampled at the spot spacing, that has standing room above it and ground to each side.
    /// </summary>
    private void CollectSurfaces(float minX, float maxX, float topY, float bottomY)
    {
        groundCandidates.Clear();

        float spacing = Mathf.Max(0.1f, spotSampleSpacing);
        float distance = topY - bottomY;

        for (float x = minX; x <= maxX; x += spacing)
        {
            int count = Physics.RaycastNonAlloc(new Vector3(x, topY, 0f), Vector3.down, surfaceHits, distance, environmentMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = surfaceHits[i];

                if (hit.normal.y < 0.7f || !IsStandable(x, hit.point.y))
                    continue;

                groundCandidates.Add(new GroundCandidate { X = x, SurfaceY = hit.point.y });
            }
        }
    }

    private bool IsStandable(float x, float surfaceY)
    {
        if (Physics.Raycast(new Vector3(x, surfaceY + 0.05f, 0f), Vector3.up, Bounds.size.y, environmentMask, QueryTriggerInteraction.Ignore))
            return false;

        return HasGroundAt(x - spotEdgeInset, surfaceY) && HasGroundAt(x + spotEdgeInset, surfaceY);
    }

    private bool HasGroundAt(float x, float surfaceY)
    {
        return Physics.Raycast(new Vector3(x, surfaceY + 0.2f, 0f), Vector3.down, 0.4f, environmentMask, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// The nearest climbable the enemy can get onto at a clear shot height, and that height, skipping
    /// climbables near the player. Checks at most the reach check limit for routes.
    /// </summary>
    private bool TryFindExistingClimbable(Vector3 playerCenter, out Climbable bestClimbable, out float bestCenterY)
    {
        bestClimbable = null;
        bestCenterY = 0f;

        climbableCandidates.Clear();

        for (int i = 0; i < Climbable.Active.Count; i++)
        {
            Climbable climbable = Climbable.Active[i];

            if (!IsNearPlayer(climbable.X, playerCenter))
                climbableCandidates.Add(climbable);
        }

        Vector3 center = Bounds.center;
        climbableCandidates.Sort((a, b) => ClimbableDistance(a, center).CompareTo(ClimbableDistance(b, center)));

        int reachChecks = 0;

        foreach (Climbable climbable in climbableCandidates)
        {
            if (!TryFindShotHeight(climbable.X, climbable.Top, climbable.Bottom, playerCenter, climbable.Bottom, 0f, float.PositiveInfinity, false, out float centerY))
                continue;

            if (reachChecks >= maxReachChecks)
                return false;

            reachChecks++;

            if (!CanReachClimbable(climbable, centerY))
                continue;

            bestClimbable = climbable;
            bestCenterY = centerY;
            return true;
        }

        return false;
    }

    private static float ClimbableDistance(Climbable climbable, Vector3 position)
    {
        return Vector3.Distance(position, new Vector3(climbable.X, climbable.Bottom, 0f));
    }

    /// <summary>
    /// The spot on the ground under the enemy, nearest to it, below an environment underside where a
    /// rope fired straight up would anchor and hang to this ground with a clear shot height. Skips spots
    /// near the player.
    /// </summary>
    private bool TryFindRopeFireSpot(Vector3 playerCenter, out Vector3 spot)
    {
        spot = Vector3.zero;

        if (!TryGetGroundSpan(out float minX, out float maxX, out float surfaceY))
            return false;

        float headHeight = Bounds.size.y;

        foreach (float x in SpanSamples(minX, maxX))
        {
            if (IsNearPlayer(x, playerCenter))
                continue;

            Vector3 head = new Vector3(x, surfaceY + headHeight, 0f);

            if (!Physics.Raycast(head, Vector3.up, out RaycastHit hit, maxRopeCeilingHeight, environmentMask, QueryTriggerInteraction.Ignore))
                continue;

            if (Vector3.Angle(hit.normal, Vector3.down) > ropeAnchorNormalTolerance)
                continue;

            if (!TryFindShotHeight(x, hit.point.y, surfaceY, playerCenter, surfaceY, 0f, float.PositiveInfinity, false, out _))
                continue;

            spot = new Vector3(x, surfaceY + 0.1f, 0f);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The nearest reachable spot below a climbable ledge whose platform the enemy cannot reach, where a rope
    /// fired straight up catches the ledge and the platform gives a clear shot. Skips spots near the player and
    /// ledges that already have a climbable. Checks at most the reach check limit for routes.
    /// </summary>
    private bool TryFindLedgeRopeFireSpot(Vector3 playerCenter, out Vector3 spot)
    {
        spot = Vector3.zero;

        Vector3 center = Bounds.center;
        float centerHeight = center.y - Bounds.min.y;

        ledgeCandidates.Clear();

        foreach (ClimbableEdge edge in FindObjectsByType<ClimbableEdge>(FindObjectsSortMode.None))
        {
            float fireX = edge.LipX + edge.OutwardDirection * ledgeRopeFireOffset;

            if (Mathf.Abs(fireX - center.x) > spotSearchRadius || IsNearPlayer(fireX, playerCenter) || HasClimbableAtLedge(edge))
                continue;

            ledgeCandidates.Add(edge);
        }

        ledgeCandidates.Sort((a, b) => Mathf.Abs(a.LipX - center.x).CompareTo(Mathf.Abs(b.LipX - center.x)));

        int reachChecks = 0;

        foreach (ClimbableEdge edge in ledgeCandidates)
        {
            float fireX = edge.LipX + edge.OutwardDirection * ledgeRopeFireOffset;

            if (!Physics.Raycast(new Vector3(fireX, edge.LipY - 0.05f, 0f), Vector3.down, out RaycastHit ground, maxRopeCeilingHeight, environmentMask, QueryTriggerInteraction.Ignore))
                continue;

            if (edge.LipY - ground.point.y < Bounds.size.y)
                continue;

            float platformX = edge.LipX - edge.OutwardDirection * ledgePlatformInset;
            Vector3 platformCenter = new Vector3(platformX, edge.LipY + centerHeight, 0f);

            if (!HasClearShot(platformCenter, playerCenter, false))
                continue;

            if (reachChecks >= maxReachChecks)
                return false;

            reachChecks++;

            Vector3 fireSpot = new Vector3(fireX, ground.point.y + 0.1f, 0f);

            if (CanReachPosition(new Vector3(platformX, edge.LipY + 0.1f, 0f)) || !CanReachPosition(fireSpot))
                continue;

            spot = fireSpot;
            return true;
        }

        return false;
    }

    /// <summary>Whether a climbable already hangs from the ledge's lip.</summary>
    private bool HasClimbableAtLedge(ClimbableEdge edge)
    {
        for (int i = 0; i < Climbable.Active.Count; i++)
        {
            Climbable climbable = Climbable.Active[i];

            if (Mathf.Abs(climbable.X - edge.LipX) <= ledgeRopeFireOffset + 0.5f && Mathf.Abs(climbable.Top - edge.LipY) <= 0.5f)
                return true;
        }

        return false;
    }

    private bool IsNearPlayer(float x, Vector3 playerCenter)
    {
        return Mathf.Abs(x - playerCenter.x) < ropePlayerClearance;
    }

    /// <summary>X positions along a ground span, starting at the enemy and moving outward alternating sides.</summary>
    private IEnumerable<float> SpanSamples(float minX, float maxX)
    {
        float spacing = Mathf.Max(0.1f, spotSampleSpacing);
        float startX = minX + spotEdgeInset;
        float endX = maxX - spotEdgeInset;

        if (endX < startX)
            yield break;

        float currentX = Mathf.Clamp(Bounds.center.x, startX, endX);
        int steps = Mathf.CeilToInt((endX - startX) / spacing);

        yield return currentX;

        for (int step = 1; step <= steps; step++)
        {
            float right = currentX + step * spacing;
            float left = currentX - step * spacing;

            if (right <= endX)
                yield return right;

            if (left >= startX)
                yield return left;
        }
    }

    #endregion


    #region Shot Check

    /// <summary>
    /// Whether an arrow fired from an enemy centered at a point reaches the player: the player is within
    /// the bow's assist range, the arc that reaches the player is within the assist correction of the
    /// forward tilt or forward air angle, and the flight passes no environment or other scene object.
    /// </summary>
    private bool HasClearShot(Vector3 center, Vector3 playerCenter, bool aerial)
    {
        Trajectory trajectory = bowTrajectory;

        if (trajectory == null)
            return false;

        float side = playerCenter.x >= center.x ? 1f : -1f;
        Vector3 origin = ArrowOrigin(center, side);
        Vector3 offset = playerCenter - origin;

        if (offset.magnitude > trajectory.AssistRange || Mathf.Abs(offset.x) < 0.01f)
            return false;

        if (!trajectory.TrySolveAngles(offset, trajectory.Speed, out float lowAngle, out _))
            return false;

        float slotAngle = aerial ? trajectory.ForwardAirAngle : trajectory.ForwardTiltAngle;
        float forwardAngle = side >= 0f ? slotAngle : 180f - slotAngle;

        if (Mathf.Abs(Mathf.DeltaAngle(forwardAngle, lowAngle)) > trajectory.AssistMaxCorrection)
            return false;

        return IsFlightClear(origin, playerCenter, lowAngle, trajectory);
    }

    /// <summary>
    /// The weapon root's current offset from the enemy's center, moved to the given center and mirrored
    /// to the side. The center itself when there is no weapon.
    /// </summary>
    private Vector3 ArrowOrigin(Vector3 center, float side)
    {
        if (weaponRoot == null)
            return center;

        Vector3 offset = weaponRoot.transform.position - Bounds.center;
        float facing = IsFacingRightDirection ? 1f : -1f;

        return center + new Vector3(Mathf.Abs(offset.x) * (offset.x * facing >= 0f ? side : -side), offset.y, 0f);
    }

    /// <summary>
    /// Traces the arrow's arc in segments up to the player's horizontal position. Hits on this enemy,
    /// the player and projectiles are ignored.
    /// </summary>
    private bool IsFlightClear(Vector3 origin, Vector3 target, float angle, Trajectory trajectory)
    {
        float horizontalSpeed = Mathf.Abs(Mathf.Cos(angle * Mathf.Deg2Rad)) * trajectory.Speed;

        if (horizontalSpeed <= 0.01f)
            return false;

        float duration = Mathf.Abs(target.x - origin.x) / horizontalSpeed;
        int segments = Mathf.Max(1, flightCheckSegments);
        Vector3 previous = origin;

        for (int i = 1; i <= segments; i++)
        {
            Vector3 point = origin + trajectory.OffsetAt(angle, trajectory.Speed, duration * i / segments);
            Vector3 segment = point - previous;
            float length = segment.magnitude;

            if (length > 0f && IsSegmentBlocked(previous, segment / length, length))
                return false;

            previous = point;
        }

        return true;
    }

    private bool IsSegmentBlocked(Vector3 start, Vector3 direction, float length)
    {
        int count = Physics.SphereCastNonAlloc(start, arrowClearanceRadius, direction, shotHits, length, shotBlockingMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (!IsIgnoredShotHit(shotHits[i].collider))
                return true;
        }

        return false;
    }

    private bool IsIgnoredShotHit(Collider hitCollider)
    {
        SceneObject owner = hitCollider.GetComponentInParent<SceneObject>();

        if (owner == null)
            return false;

        return owner == this || owner == TargetPlayer || owner is Projectile;
    }

    #endregion


    #region Gizmos

    protected override void DrawArchetypeGizmos()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(ArrowOrigin(Bounds.center, IsFacingRightDirection ? 1f : -1f), arrowClearanceRadius);

        Gizmos.color = Color.magenta;
        Vector3 feet = new Vector3(Bounds.center.x, Bounds.min.y, 0f);
        Gizmos.DrawLine(feet + Vector3.left * preferredDistance, feet + Vector3.right * preferredDistance);

        if (!Application.isPlaying)
            return;

        Gizmos.color = Color.cyan;

        switch (plan)
        {
            case Plan.GroundSpot:
            case Plan.FireRope:
                Gizmos.DrawWireCube(planSpot, Vector3.one * 0.4f);
                break;

            case Plan.Climbable:
                if (planClimbable != null)
                {
                    Gizmos.DrawLine(new Vector3(planClimbable.X, planClimbable.Bottom, 0f), new Vector3(planClimbable.X, planClimbable.Top, 0f));
                    Gizmos.DrawWireSphere(new Vector3(planClimbable.X, planClimbableY, 0f), 0.3f);
                }
                break;
        }

        if (IsClimbing && hasClimbTargetY && climbTargetOf != null)
            Gizmos.DrawWireSphere(new Vector3(climbTargetOf.X, climbTargetY, 0f), 0.3f);

        Gizmos.color = Color.yellow;

        switch (relocation)
        {
            case Relocation.ClimbHeight:
                if (CurrentClimbable != null)
                    Gizmos.DrawWireSphere(new Vector3(CurrentClimbable.X, relocationTargetY, 0f), 0.35f);
                break;

            case Relocation.GroundSpot:
                Gizmos.DrawWireCube(relocationSpot, Vector3.one * 0.35f);
                break;

            case Relocation.Big:
                Gizmos.DrawWireCube(bigMoveFrom, new Vector3(bigMoveMinDistance * 2f, aboveThreshold * 2f, 0.1f));
                break;
        }
    }

    #endregion
}
