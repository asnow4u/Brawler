using UnityEngine;

/// <summary>Delays an enemy waits through before its next action, each started by an event.</summary>
[CreateAssetMenu(fileName = "EnemyCooldownData", menuName = "ScriptableObjects/SceneObject/Enemy Cooldowns")]
internal class EnemyCooldownData : ScriptableObject
{
    [Tooltip("How long the enemy holds still after the alert reaction starts. Action recovery is delayed until it ends.")]
    [SerializeField] private Cooldown alertPause = new Cooldown(0.5f, 0.15f);
    [Tooltip("Started when the enemy lands.")]
    [SerializeField] private Cooldown landing = new Cooldown(0.4f, 0.2f);
    [Tooltip("Started when the enemy leaves hitstun.")]
    [SerializeField] private Cooldown hitStunEnd = new Cooldown(0.5f, 0.3f);
    [Tooltip("Started when the enemy leaves stagger.")]
    [SerializeField] private Cooldown staggerEnd = new Cooldown(0.5f, 0.3f);

    public Cooldown AlertPause => alertPause;
    public Cooldown Landing => landing;
    public Cooldown HitStunEnd => hitStunEnd;
    public Cooldown StaggerEnd => staggerEnd;
}
