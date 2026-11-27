using UnityEngine;

[CreateAssetMenu(fileName = "Impact", menuName = "ScriptableObjects/SceneObject/Effects/Impact")]
public class ImpactEffectData : EffectData
{
    [Tooltip("Particle prefab played at the contact point when a hitstun bounce or splat hits the environment. Its +Z is pointed along the surface normal.")]
    public ParticleSystem BouncePrefab;
    [Tooltip("Particle prefab played at the contact point when an environment contact is teched. Its +Z is pointed along the surface normal. Falls back to the bounce prefab when empty.")]
    public ParticleSystem TechPrefab;

    [Tooltip("Impact speed at which the effect plays at its smallest.")]
    public float MinImpactSpeed = 1f;
    [Tooltip("Impact speed at which the effect plays at its largest.")]
    public float MaxImpactSpeed = 25f;
    [Tooltip("Uniform scale of the effect at Min Impact Speed.")]
    public float MinScale = 0.5f;
    [Tooltip("Uniform scale of the effect at Max Impact Speed.")]
    public float MaxScale = 1.5f;
    [Tooltip("Particles emitted per play at Min Impact Speed.")]
    public int MinBurstCount = 6;
    [Tooltip("Particles emitted per play at Max Impact Speed.")]
    public int MaxBurstCount = 30;
}
