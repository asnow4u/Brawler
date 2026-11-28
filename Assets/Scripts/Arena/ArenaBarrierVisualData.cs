using UnityEngine;

/// <summary>Raise, lower, bounce and break through tunables for ArenaBarrierVisual.</summary>
[CreateAssetMenu(fileName = "ArenaBarrierVisual", menuName = "ScriptableObjects/Arena/Barrier Visual")]
public class ArenaBarrierVisualData : ScriptableObject
{
    [Header("Raise")]
    [Tooltip("Seconds from the raise until the last triangle is fully in.")]
    [Min(0.01f)]
    [SerializeField] private float raiseDuration = 0.4f;
    [Tooltip("Seconds for one triangle to grow from its centroid and fade in.")]
    [Min(0.01f)]
    [SerializeField] private float raiseTriangleDuration = 0.12f;
    [Tooltip("Maximum random delay added to each triangle's raise start, in seconds.")]
    [Min(0f)]
    [SerializeField] private float raiseJitter = 0.06f;

    [Header("Lower")]
    [Tooltip("Seconds from the lower until the last triangle is gone and the visual is hidden.")]
    [Min(0.01f)]
    [SerializeField] private float lowerDuration = 0.3f;
    [Tooltip("Seconds for one triangle to shrink to its centroid and fade out.")]
    [Min(0.01f)]
    [SerializeField] private float lowerTriangleDuration = 0.18f;
    [Tooltip("Maximum random delay added to each triangle's lower start, in seconds.")]
    [Min(0f)]
    [SerializeField] private float lowerJitter = 0.12f;

    [Header("Placement")]
    [Tooltip("Offset of the bands along Z from the wall centers, in world units.")]
    [SerializeField] private float depthOffset = 0f;

    [Header("Bounce Strength")]
    [Tooltip("Impact speed at which the bounce flash and ripple use their minimum values.")]
    [Min(0f)]
    [SerializeField] private float minImpactSpeed = 2f;
    [Tooltip("Impact speed at which the bounce flash and ripple use their maximum values.")]
    [Min(0f)]
    [SerializeField] private float maxImpactSpeed = 20f;

    [Header("Bounce Flash")]
    [Tooltip("Flash brightness at the minimum impact speed.")]
    [Min(0f)]
    [SerializeField] private float flashBrightnessMin = 0.3f;
    [Tooltip("Flash brightness at the maximum impact speed.")]
    [Min(0f)]
    [SerializeField] private float flashBrightnessMax = 3f;
    [Tooltip("Distance the flash reaches from the impact point at the minimum impact speed, in world units.")]
    [Min(0f)]
    [SerializeField] private float flashRadiusMin = 0.8f;
    [Tooltip("Distance the flash reaches from the impact point at the maximum impact speed, in world units.")]
    [Min(0f)]
    [SerializeField] private float flashRadiusMax = 2.5f;
    [Tooltip("Seconds for the flash to fade.")]
    [Min(0.01f)]
    [SerializeField] private float flashDuration = 0.25f;

    [Header("Bounce Ripple")]
    [Tooltip("Radius the ripple ring reaches at the minimum impact speed, in world units.")]
    [Min(0f)]
    [SerializeField] private float rippleRadiusMin = 1.5f;
    [Tooltip("Radius the ripple ring reaches at the maximum impact speed, in world units.")]
    [Min(0f)]
    [SerializeField] private float rippleRadiusMax = 8f;
    [Tooltip("Seconds for the ripple to spread and fade at the minimum impact speed.")]
    [Min(0.01f)]
    [SerializeField] private float rippleDurationMin = 0.25f;
    [Tooltip("Seconds for the ripple to spread and fade at the maximum impact speed.")]
    [Min(0.01f)]
    [SerializeField] private float rippleDurationMax = 0.7f;
    [Tooltip("Ripple brightness at the minimum impact speed.")]
    [Min(0f)]
    [SerializeField] private float rippleBrightnessMin = 0.2f;
    [Tooltip("Ripple brightness at the maximum impact speed.")]
    [Min(0f)]
    [SerializeField] private float rippleBrightnessMax = 1.6f;
    [Tooltip("Distance on each side of the ripple ring that lights triangles, in world units.")]
    [Min(0.01f)]
    [SerializeField] private float rippleWidth = 1.2f;

    [Header("Break Through")]
    [Tooltip("Flash brightness at a break through.")]
    [Min(0f)]
    [SerializeField] private float breakFlashBrightness = 6f;
    [Tooltip("Distance the break through flash reaches from the impact point, in world units.")]
    [Min(0f)]
    [SerializeField] private float breakFlashRadius = 3.5f;
    [Tooltip("Seconds for the break through flash to fade.")]
    [Min(0.01f)]
    [SerializeField] private float breakFlashDuration = 0.35f;
    [Tooltip("Radius the break through ripple ring reaches, in world units.")]
    [Min(0f)]
    [SerializeField] private float breakRippleRadius = 9f;
    [Tooltip("Seconds for the break through ripple to spread and fade.")]
    [Min(0.01f)]
    [SerializeField] private float breakRippleDuration = 0.6f;
    [Tooltip("Break through ripple brightness.")]
    [Min(0f)]
    [SerializeField] private float breakRippleBrightness = 2f;

    [Header("Hole")]
    [Tooltip("Triangles with their centroid within this distance of the break through point disappear, in world units.")]
    [Min(0.01f)]
    [SerializeField] private float holeRadius = 1.5f;
    [Tooltip("Seconds from the break through until the last hole triangle is back in.")]
    [Min(0.01f)]
    [SerializeField] private float resealDuration = 0.6f;
    [Tooltip("Seconds for one hole triangle to grow from its centroid and fade in.")]
    [Min(0.01f)]
    [SerializeField] private float resealTriangleDuration = 0.15f;
    [Tooltip("Maximum random delay added to each hole triangle's reseal start, in seconds.")]
    [Min(0f)]
    [SerializeField] private float resealJitter = 0.05f;

    [Header("Shards")]
    [Tooltip("Shard particle prefab spawned at each break through.")]
    [SerializeField] private ArenaBarrierShards shardPrefab;

    public float RaiseDuration => raiseDuration;
    public float RaiseTriangleDuration => raiseTriangleDuration;
    public float RaiseJitter => raiseJitter;
    public float LowerDuration => lowerDuration;
    public float LowerTriangleDuration => lowerTriangleDuration;
    public float LowerJitter => lowerJitter;
    public float DepthOffset => depthOffset;

    public float MinImpactSpeed => minImpactSpeed;
    public float MaxImpactSpeed => maxImpactSpeed;

    public float FlashBrightnessMin => flashBrightnessMin;
    public float FlashBrightnessMax => flashBrightnessMax;
    public float FlashRadiusMin => flashRadiusMin;
    public float FlashRadiusMax => flashRadiusMax;
    public float FlashDuration => flashDuration;

    public float RippleRadiusMin => rippleRadiusMin;
    public float RippleRadiusMax => rippleRadiusMax;
    public float RippleDurationMin => rippleDurationMin;
    public float RippleDurationMax => rippleDurationMax;
    public float RippleBrightnessMin => rippleBrightnessMin;
    public float RippleBrightnessMax => rippleBrightnessMax;
    public float RippleWidth => rippleWidth;

    public float BreakFlashBrightness => breakFlashBrightness;
    public float BreakFlashRadius => breakFlashRadius;
    public float BreakFlashDuration => breakFlashDuration;
    public float BreakRippleRadius => breakRippleRadius;
    public float BreakRippleDuration => breakRippleDuration;
    public float BreakRippleBrightness => breakRippleBrightness;

    public float HoleRadius => holeRadius;
    public float ResealDuration => resealDuration;
    public float ResealTriangleDuration => resealTriangleDuration;
    public float ResealJitter => resealJitter;

    public ArenaBarrierShards ShardPrefab => shardPrefab;
}
