using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(ISceneObject))]
[RequireComponent(typeof(Rigidbody))]
public abstract class HurtBoxHandler : MonoBehaviour, IHurtBoxHandler, IHurtBoxHandlerEditor
{
    protected ISceneObject sceneObject;
    protected Rigidbody rb;
    private IRespawnable respawnable;

    //Hurt boxs
    protected IHurtBox[] hurtBoxes;
    private IHitInterceptor[] interceptors;

    protected List<Guid> lastHitBy;
    public Guid[] LastHitBy => lastHitBy.ToArray();

    [Header("Damage")]
    [SerializeField] protected float damageTaken = 0;
    public float DamageTaken => damageTaken;
    
    [Header("Knockback")]
    [Tooltip("Exponential growth of damage-scaled knockback. Lower = smoother curve, higher = sharper ramp at high damage.")]
    [SerializeField] private float exGrowth = 2.0f;
    [Tooltip("Multiplier on the damage-scaled portion. Controls how much added force comes from damage scaling.")]
    [SerializeField] private float damageForceScale = 0.2f;
    protected Vector3 knockBackVelocity;    

    public event Action<KnockBackHitData> OnHitEvent;

    protected virtual void Awake()
    {
        sceneObject = GetComponent<ISceneObject>();
        rb = GetComponent<Rigidbody>();
        lastHitBy = new List<Guid>();
        interceptors = GetComponents<IHitInterceptor>();
        respawnable = GetComponent<IRespawnable>();

        //Get hurtboxs
        hurtBoxes = CollectHurtBoxs();
        if (hurtBoxes.Length == 0)
            Debug.LogWarning("HurtBoxHandler: No Hurtboxs where found on", gameObject);

        RegisterToEvents();
    }

    protected virtual IHurtBox[] CollectHurtBoxs()
    {
        return GetComponentsInChildren<HurtBox>(true);
    }

    protected virtual void RegisterToEvents()
    {
        foreach (HurtBox hurtBox in hurtBoxes)
            hurtBox.SetReceiver(ReceiveHit);

        if (respawnable != null)
            respawnable.RespawnedEvent += OnRespawned;
    }

    private void OnDestroy()
    {
        UnRegisterFromEvents();
    }

    protected virtual void UnRegisterFromEvents()
    {
        foreach (HurtBox hurtBox in hurtBoxes)
            hurtBox.SetReceiver(null);

        if (respawnable != null)
            respawnable.RespawnedEvent -= OnRespawned;
    }

    /// <summary>Resets damage taken to zero and clears the last knockback and hit record.</summary>
    protected virtual void OnRespawned()
    {
        damageTaken = 0f;
        ApplyDamageLock();

        knockBackVelocity = Vector3.zero;
        lastHitBy.Clear();
    }    

    /// <summary>Offers the hit to each interceptor. Applies it when none claims it.</summary>
    private HitResponse ReceiveHit(HitData hitData)
    {
        if (hitData == null || !hitData.IsValid())
            return HitResponse.Ignored;

        foreach (IHitInterceptor interceptor in interceptors)
        {
            if (interceptor.TryIntercept(hitData, out HitResponse response))
                return response;
        }

        OnHit(hitData);
        return HitResponse.Hit;
    }

    protected virtual void OnHit(HitData hitData)
    {
        if (hitData == null || !hitData.IsValid())
            return;

        //Damage and Knockback
        ApplyDamageLock();
        damageTaken += hitData.Damage;

        knockBackVelocity = CalculateKnockbackVelocity(hitData.Influence, damageTaken, hitData.LaunchAngle, rb.mass, hitData.BaseForce);

        ApplyDamageLock();

        OnHitEvent?.Invoke(new KnockBackHitData(knockBackVelocity, hitData));
    }

    private Vector3 CalculateKnockbackVelocity(float influence, float totalDamage, float launchAngle, float mass, float hitBaseForce)
    {
        float force = hitBaseForce + influence * Mathf.Pow(totalDamage, exGrowth) * damageForceScale;
        float velocity = force / mass;

        float xLaunch = Mathf.Cos(launchAngle * Mathf.Deg2Rad);
        float yLaunch = Mathf.Sin(launchAngle * Mathf.Deg2Rad);
        Vector3 launchDirection = new Vector2(xLaunch, yLaunch);

        return launchDirection * velocity;
    }    

    #region Editor Debug

    [Header("Debug")]
    [SerializeField, HideInInspector] private bool debugMode;
    [SerializeField, HideInInspector] private float debugBaseForce = 1200f;
    [SerializeField, HideInInspector] private float debugInfluence = 1f;
    [SerializeField, HideInInspector] private float debugLaunchAngle = 45f;
    [SerializeField, HideInInspector] private float debugDamage = 10f;
    [SerializeField, HideInInspector] private float debugDelaySeconds = 0f;
    [SerializeField, HideInInspector] private bool debugLockDamage;
    [SerializeField, HideInInspector] private float debugLockedDamage = 0f;

    private bool IsDamageLocked => debugMode && debugLockDamage;

    public bool DebugMode => debugMode;
    public float DebugBaseForce => debugBaseForce;
    public float DebugInfluence => debugInfluence;
    public float DebugLaunchAngle => debugLaunchAngle;
    public float DebugDamage => debugDamage;
    public float DebugDelaySeconds => debugDelaySeconds;
    public bool DebugLockDamage => debugLockDamage;
    public float DebugLockedDamage => debugLockedDamage;

    public void SetDebugMode(bool value)
    {
        debugMode = value;
        ApplyDamageLock();
    }

    public void SetDebugLockDamage(bool value)
    {
        debugLockDamage = value;
        ApplyDamageLock();
    }

    public void SetDebugLockedDamage(float value)
    {
        debugLockedDamage = Mathf.Max(0f, value);
        ApplyDamageLock();
    }

    /// <summary>Sets damage taken to the locked damage while the lock is active.</summary>
    private void ApplyDamageLock()
    {
        if (IsDamageLocked)
            damageTaken = debugLockedDamage;
    }

    public void SetDebugBaseForce(float value)
    {
        debugBaseForce = Mathf.Max(0f, value);
    }

    public void SetDebugInfluence(float value)
    {
        debugInfluence = Mathf.Clamp01(value);
    }

    public void SetDebugLaunchAngle(float value)
    {
        debugLaunchAngle = Mathf.Clamp(value, 0f, 360f);
    }

    public void SetDebugDamage(float value)
    {
        debugDamage = value;
    }

    public void SetDebugDelaySeconds(float value)
    {
        debugDelaySeconds = Mathf.Max(0f, value);
    }

    public void ApplyDebugDamage()
    {
        if (debugDelaySeconds <= 0f)
        {
            HitData immediateHitData = new HitData(debugBaseForce, debugInfluence, debugLaunchAngle, debugDamage, 0f, transform.position);
            immediateHitData.SourcePosition = transform.position;
            ReceiveHit(immediateHitData);
            return;
        }

        StartCoroutine(ApplyDebugDamageAfterDelay(debugDelaySeconds));
    }

    private IEnumerator ApplyDebugDamageAfterDelay(float delaySeconds)
    {
        yield return new WaitForSeconds(delaySeconds);

        HitData hitData = new HitData(debugBaseForce, debugInfluence, debugLaunchAngle, debugDamage, 0f, transform.position);
        hitData.SourcePosition = transform.position;
        ReceiveHit(hitData);
    }

    #endregion
}
