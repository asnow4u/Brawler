using UnityEngine;

/// <summary>
/// Break through shards for the arena barrier. Play emits a ring of spinning triangle shards from inside the hole,
/// flying outward from the impact point in the XY plane, and a faster burst along the travel direction. The
/// particle system is non-looping with a Destroy stop action, so the object removes itself when the shards are gone.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class ArenaBarrierShards : MonoBehaviour
{
    [Header("Ring")]
    [Tooltip("Shards emitted from inside the hole, flying outward from the impact point.")]
    [Min(0)]
    [SerializeField] private int ringCount = 18;
    [Tooltip("Ring shard speed range, in world units per second.")]
    [SerializeField] private Vector2 ringSpeed = new Vector2(3f, 8f);
    [Tooltip("Ring shard size range, in world units.")]
    [SerializeField] private Vector2 ringSize = new Vector2(0.35f, 0.8f);
    [Tooltip("Ring shard lifetime range, in seconds.")]
    [SerializeField] private Vector2 ringLifetime = new Vector2(0.45f, 0.8f);

    [Header("Burst")]
    [Tooltip("Shards emitted at the impact point, flying along the travel direction.")]
    [Min(0)]
    [SerializeField] private int burstCount = 14;
    [Tooltip("Burst shard speed range, in world units per second.")]
    [SerializeField] private Vector2 burstSpeed = new Vector2(12f, 22f);
    [Tooltip("Maximum angle between a burst shard's direction and the travel direction, in degrees.")]
    [Range(0f, 90f)]
    [SerializeField] private float burstSpread = 25f;
    [Tooltip("Burst shard size range, in world units.")]
    [SerializeField] private Vector2 burstSize = new Vector2(0.2f, 0.5f);
    [Tooltip("Burst shard lifetime range, in seconds.")]
    [SerializeField] private Vector2 burstLifetime = new Vector2(0.35f, 0.6f);

    [Header("All Shards")]
    [Tooltip("Spin speed range, in degrees per second.")]
    [SerializeField] private Vector2 spinSpeed = new Vector2(180f, 720f);
    [Tooltip("Maximum speed along Z added to each shard, in world units per second.")]
    [Min(0f)]
    [SerializeField] private float depthSpeed = 2f;
    [Tooltip("Start color of each shard. Multiplies the shard material.")]
    [SerializeField] private Color startColor = Color.white;

    private ParticleSystem system;

    private void Awake()
    {
        system = GetComponent<ParticleSystem>();
    }

    /// <summary>Emits the ring and burst shards. Point is in world space; normal points into the arena.</summary>
    public void Play(Vector3 point, Vector3 normal, Vector3 direction, float holeRadius)
    {
        if (system == null)
            system = GetComponent<ParticleSystem>();

        system.Play();

        ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams { startColor = startColor };

        for (int i = 0; i < ringCount; i++)
        {
            Vector2 offset = Random.insideUnitCircle * holeRadius;
            Vector2 outward = offset.sqrMagnitude > 1e-4f ? offset.normalized : Random.insideUnitCircle.normalized;

            emit.position = point + new Vector3(offset.x, offset.y, 0f);
            emit.velocity = new Vector3(outward.x, outward.y, 0f) * Random.Range(ringSpeed.x, ringSpeed.y) + DepthVelocity();
            emit.startSize = Random.Range(ringSize.x, ringSize.y);
            emit.startLifetime = Random.Range(ringLifetime.x, ringLifetime.y);
            SetSpin(ref emit);
            system.Emit(emit, 1);
        }

        Vector3 travel = direction.sqrMagnitude > 1e-6f ? direction.normalized : -normal;

        for (int i = 0; i < burstCount; i++)
        {
            Vector3 shardDirection = Quaternion.AngleAxis(Random.Range(-burstSpread, burstSpread), Vector3.forward) * travel;

            emit.position = point;
            emit.velocity = shardDirection * Random.Range(burstSpeed.x, burstSpeed.y) + DepthVelocity();
            emit.startSize = Random.Range(burstSize.x, burstSize.y);
            emit.startLifetime = Random.Range(burstLifetime.x, burstLifetime.y);
            SetSpin(ref emit);
            system.Emit(emit, 1);
        }
    }

    private Vector3 DepthVelocity()
    {
        return new Vector3(0f, 0f, Random.Range(-depthSpeed, depthSpeed));
    }

    private void SetSpin(ref ParticleSystem.EmitParams emit)
    {
        emit.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
        emit.angularVelocity3D = Random.onUnitSphere * Random.Range(spinSpeed.x, spinSpeed.y);
    }
}
