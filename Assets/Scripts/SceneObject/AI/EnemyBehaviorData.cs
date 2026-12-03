using UnityEngine;

/// <summary>Engagement settings for an enemy: awareness, alert, flee and idle behavior.</summary>
[CreateAssetMenu(fileName = "EnemyBehaviorData", menuName = "ScriptableObjects/SceneObject/Enemy Behavior")]
internal class EnemyBehaviorData : ScriptableObject
{
    [Header("Awareness")]
    [Tooltip("Distance from the enemy at which the player is engaged, in world units.")]
    [SerializeField] private float engageRadius = 12f;
    [Tooltip("Distance from home at which a chase is released, in world units.")]
    [SerializeField] private float disengageRadius = 18f;
    [Tooltip("How long the enemy waits at the player's last known position before returning, in seconds.")]
    [SerializeField] private float searchWaitDuration = 1f;
    [Tooltip("Layers that block sight.")]
    [SerializeField] private LayerMask sightBlockingMask;

    [Header("Alert")]
    [Tooltip("Distance from the enemy within which it alerts others to the player while engaged, in world units. 0 disables broadcasting.")]
    [Min(0f)]
    [SerializeField] private float broadcastRadius = 22f;
    [Tooltip("How long the enemy must be unaware of the player before becoming aware starts the alert reaction again, in seconds.")]
    [Min(0f)]
    [SerializeField] private float alertRearmTime = 2f;

    [Header("Flee")]
    [Tooltip("Distance away from the player the enemy paths to while fleeing, in world units.")]
    [SerializeField] private float fleeDistance = 10f;
    [Tooltip("How long the player must stay outside the engage radius before a fleeing enemy returns home, in seconds.")]
    [SerializeField] private float fleeClearDuration = 2f;
    [Tooltip("Time between choices of where to flee to, in seconds.")]
    [SerializeField] private float fleeRepathInterval = 0.5f;

    [Header("Idle Behavior")]
    [SerializeField] private EnemyIdleBehavior idleBehavior = EnemyIdleBehavior.Post;
    [Tooltip("Used when Idle Behavior is Patrol.")]
    [SerializeField] private PatrolSettings patrol = new PatrolSettings();

    public float EngageRadius => engageRadius;
    public float DisengageRadius => disengageRadius;
    public float SearchWaitDuration => searchWaitDuration;
    public LayerMask SightBlockingMask => sightBlockingMask;

    public float BroadcastRadius => broadcastRadius;
    public float AlertRearmTime => alertRearmTime;

    public float FleeDistance => fleeDistance;
    public float FleeClearDuration => fleeClearDuration;
    public float FleeRepathInterval => fleeRepathInterval;

    public EnemyIdleBehavior IdleBehavior => idleBehavior;
    public PatrolSettings Patrol => patrol;


    private void Reset()
    {
        sightBlockingMask = LayerMask.GetMask("Environment");
    }
}
