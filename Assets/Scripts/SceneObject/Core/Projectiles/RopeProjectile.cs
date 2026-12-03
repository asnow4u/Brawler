using UnityEngine;

/// <summary>
/// A projectile that hangs a rope when it hits the underside of an environment surface or passes a
/// climbable ledge. On an underside the rope is anchored at the contact point; on a ledge it hangs from the
/// ledge's lip, just outside the wall. The rope reaches down to the next environment surface below, or to
/// the level bottom kill line when there is none. Any other environment contact removes the projectile.
/// </summary>
public class RopeProjectile : Projectile
{
    [Header("Rope")]
    [Tooltip("Rope spawned at the anchor point.")]
    [SerializeField] private Rope ropePrefab;

    [Tooltip("Largest angle in degrees between the contact normal and straight down that still anchors.")]
    [Range(0f, 90f)]
    [SerializeField] private float anchorNormalTolerance = 20f;

    [Header("Ledge")]
    [Tooltip("Distance from the projectile's path within which a climbable ledge's collider catches it, in world units.")]
    [SerializeField] private float ledgeCatchRadius = 0.35f;
    [Tooltip("Distance outward from the ledge's lip that the rope hangs, in world units.")]
    [SerializeField] private float ledgeHangOffset = 0.15f;

    private const float RaySkin = 0.01f;

    private readonly Collider[] ledgeHits = new Collider[4];
    private Vector3 lastPosition;
    private bool caught;


    protected override void Awake()
    {
        base.Awake();

        lastPosition = transform.position;
    }

    /// <summary>Hangs a rope from a climbable ledge passed since the last step, then removes the projectile.</summary>
    protected override void FixedUpdate()
    {
        base.FixedUpdate();

        if (caught)
            return;

        Vector3 position = transform.position;

        if (TryCatchLedge(lastPosition, position, out ClimbableEdge edge))
        {
            caught = true;
            SpawnRope(new Vector3(edge.LipX + edge.OutwardDirection * ledgeHangOffset, edge.LipY, 0f));
            Destroy(gameObject);
            return;
        }

        lastPosition = position;
    }

    /// <summary>The climbable ledge whose collider lies within the catch radius of the path between two points.</summary>
    private bool TryCatchLedge(Vector3 from, Vector3 to, out ClimbableEdge edge)
    {
        edge = null;

        int count = Physics.OverlapCapsuleNonAlloc(from, to, ledgeCatchRadius, ledgeHits, LayerMask.GetMask("Ledge"), QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
        {
            if (ledgeHits[i].TryGetComponent(out edge))
                return true;
        }

        return false;
    }

    protected override void OnEnvironmentContact(Collision collision)
    {
        ContactPoint contact = collision.GetContact(0);

        if (caught)
            return;

        caught = true;

        if (Vector3.Angle(contact.normal, Vector3.down) <= anchorNormalTolerance)
            SpawnRope(contact.point);

        Destroy(gameObject);
    }

    /// <summary>Spawns the rope with its top at the point and its bottom at the surface below or the level bottom.</summary>
    private void SpawnRope(Vector3 point)
    {
        if (ropePrefab == null)
        {
            Debug.LogError("RopeProjectile: No rope prefab assigned.", gameObject);
            return;
        }

        Vector3 anchor = new Vector3(point.x, point.y, 0f);

        if (!TryFindRopeBottom(anchor, out float bottomY))
        {
            Debug.LogWarning("RopeProjectile: No environment below and no level bottom. No rope spawned.", gameObject);
            return;
        }

        Rope rope = Instantiate(ropePrefab);
        rope.Initialize(anchor, bottomY);
    }

    /// <summary>The Y of the first environment surface below the anchor, otherwise the level bottom kill line.</summary>
    private static bool TryFindRopeBottom(Vector3 anchor, out float bottomY)
    {
        KillZoneManager killZoneManager = FindFirstObjectByType<KillZoneManager>();
        float levelBottomY = float.NegativeInfinity;
        bool hasLevelBottom = killZoneManager != null && killZoneManager.TryGetLevelBottom(out levelBottomY);

        bottomY = hasLevelBottom ? levelBottomY : float.NegativeInfinity;

        Vector3 origin = anchor + Vector3.down * RaySkin;
        float distance = hasLevelBottom ? Mathf.Max(0f, origin.y - bottomY) : Mathf.Infinity;

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, distance, LayerMask.GetMask("Environment"), QueryTriggerInteraction.Ignore))
        {
            bottomY = hit.point.y;
            return true;
        }

        return hasLevelBottom && bottomY < anchor.y;
    }
}
