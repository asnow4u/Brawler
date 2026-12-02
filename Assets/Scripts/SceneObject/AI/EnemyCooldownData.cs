using UnityEngine;

/// <summary>Delays an enemy waits through before its next action, each started by an event.</summary>
[CreateAssetMenu(fileName = "EnemyCooldownData", menuName = "ScriptableObjects/SceneObject/Enemy Cooldowns")]
internal class EnemyCooldownData : ScriptableObject
{
    [Tooltip("Started when the enemy engages the player.")]
    [SerializeField] private Cooldown engage = new Cooldown(0.5f, 0.3f);
    [Tooltip("How long the enemy holds still after becoming alert from Idle or Returning.")]
    [SerializeField] private Cooldown alertPause = new Cooldown(0.5f, 0.15f);
    [Tooltip("Started when the enemy lands.")]
    [SerializeField] private Cooldown landing = new Cooldown(0.4f, 0.2f);
    [Tooltip("Started when the enemy leaves hitstun.")]
    [SerializeField] private Cooldown hitStunEnd = new Cooldown(0.5f, 0.3f);
    [Tooltip("Started when the enemy leaves stagger.")]
    [SerializeField] private Cooldown staggerEnd = new Cooldown(0.5f, 0.3f);
    [Tooltip("Started when the enemy equips a new weapon.")]
    [SerializeField] private Cooldown weaponSwap = new Cooldown(0.6f, 0.2f);
    [Tooltip("Started when an attack ends without being interrupted by hitstun or stagger.")]
    [SerializeField] private Cooldown attack = new Cooldown(1.5f, 0.5f);

    public Cooldown Engage => engage;
    public Cooldown AlertPause => alertPause;
    public Cooldown Landing => landing;
    public Cooldown HitStunEnd => hitStunEnd;
    public Cooldown StaggerEnd => staggerEnd;
    public Cooldown WeaponSwap => weaponSwap;
    public Cooldown Attack => attack;
}
