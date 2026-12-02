using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Locks an area while the player's center is inside its trigger box: raises the barrier and begins its spawners.
/// Lowers the barrier once every spawner is cleared, then re-arms the trigger after the cooldown. Resets when the
/// player is killed while locked: spawners are reset, the barrier is lowered and the trigger is re-armed.
/// While locked, alerts every alertable scene object whose center is inside the barrier walls to the player's
/// position each physics tick, ignoring their leash. Instances its spawners spawn while locked are alerted on spawn.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class Arena : MonoBehaviour
{
    private enum ArenaState { Idle, Locked, Cooldown }

    [Header("References")]
    [SerializeField] private KillZoneManager killZoneManager;
    [SerializeField] private ArenaBarrier barrier;
    [Tooltip("Spawners that deploy while locked. Each needs Auto Start off and a Max Deployed above 0.")]
    [SerializeField] private List<Spawner> spawners = new List<Spawner>();

    [Header("Trigger")]
    [Tooltip("Time after the arena is cleared before the trigger can lock it again, in seconds.")]
    [Min(0f)]
    [SerializeField] private float rearmCooldown = 3f;

    [Header("State")]
    [SerializeField] private ArenaState curState = ArenaState.Idle;

    private const float MinAlertDepth = 10f;

    private BoxCollider trigger;
    private Coroutine rearmCoroutine;

    private ISceneObject lockedPlayer;
    private int alertMask;
    private readonly Collider[] alertHits = new Collider[64];
    private readonly HashSet<IAlertable> alertTargets = new HashSet<IAlertable>();


    #region Initialize

    private void Awake()
    {
        trigger = GetComponent<BoxCollider>();
        trigger.isTrigger = true;

        alertMask = LayerMask.GetMask("SceneObject");

        if (gameObject.layer == LayerMask.NameToLayer("Environment"))
            Debug.LogError("Arena trigger must not be on the Environment layer.", gameObject);

        if (killZoneManager == null)
            Debug.LogError("Arena needs a KillZoneManager.", gameObject);
        else
            killZoneManager.KilledEvent += OnKilled;

        if (barrier == null)
            Debug.LogError("Arena needs an ArenaBarrier.", gameObject);
        else
            barrier.Initialize(killZoneManager);

        foreach (Spawner spawner in spawners)
        {
            if (spawner == null)
                continue;

            if (spawner.AutoStart)
                Debug.LogWarning($"Arena spawner {spawner.name} has Auto Start on.", spawner);

            if (spawner.MaxDeployed == 0)
                Debug.LogWarning($"Arena spawner {spawner.name} has no Max Deployed, so the arena never clears.", spawner);

            spawner.ClearedEvent += OnSpawnerCleared;
            spawner.SpawnedEvent += OnSpawned;
        }
    }

    private void OnDestroy()
    {
        if (killZoneManager != null)
            killZoneManager.KilledEvent -= OnKilled;

        foreach (Spawner spawner in spawners)
        {
            if (spawner == null)
                continue;

            spawner.ClearedEvent -= OnSpawnerCleared;
            spawner.SpawnedEvent -= OnSpawned;
        }
    }

    #endregion


    #region Trigger

    private void OnTriggerStay(Collider other)
    {
        if (curState != ArenaState.Idle)
            return;

        Rigidbody body = other.attachedRigidbody;
        if (body == null || !body.TryGetComponent(out ISceneObject sceneObject) || sceneObject.ObjectType != SceneObjectType.Player)
            return;

        if (!ContainsXY(trigger.bounds, sceneObject.Bounds.center))
            return;

        Lock(sceneObject);
    }

    private static bool ContainsXY(Bounds bounds, Vector3 point)
    {
        return point.x >= bounds.min.x && point.x <= bounds.max.x &&
               point.y >= bounds.min.y && point.y <= bounds.max.y;
    }

    #endregion


    #region State

    private void Lock(ISceneObject player)
    {
        curState = ArenaState.Locked;
        lockedPlayer = player;

        if (barrier != null)
            barrier.Raise(trigger.bounds);

        foreach (Spawner spawner in spawners)
        {
            if (spawner == null)
                continue;

            spawner.ResetSpawner();
            spawner.Begin();
        }

        TryClear();
    }

    private void OnSpawnerCleared(Spawner spawner)
    {
        TryClear();
    }

    /// <summary>Lowers the barrier and starts the re-arm cooldown once every spawner is cleared.</summary>
    private void TryClear()
    {
        if (curState != ArenaState.Locked)
            return;

        foreach (Spawner spawner in spawners)
        {
            if (spawner != null && !spawner.IsCleared)
                return;
        }

        if (barrier != null)
            barrier.Lower();

        lockedPlayer = null;
        curState = ArenaState.Cooldown;
        rearmCoroutine = StartCoroutine(RearmAfterCooldown());
    }

    private IEnumerator RearmAfterCooldown()
    {
        if (rearmCooldown > 0f)
            yield return new WaitForSeconds(rearmCooldown);

        rearmCoroutine = null;
        curState = ArenaState.Idle;
    }

    private void OnKilled(IKillable killable, KillZoneSide side)
    {
        if (curState != ArenaState.Locked)
            return;

        if (killable is ISceneObject sceneObject && sceneObject.ObjectType == SceneObjectType.Player)
            ResetArena();
    }

    /// <summary>Resets every spawner, lowers the barrier and returns the trigger to Idle.</summary>
    private void ResetArena()
    {
        foreach (Spawner spawner in spawners)
        {
            if (spawner != null)
                spawner.ResetSpawner();
        }

        if (barrier != null)
            barrier.Lower();

        if (rearmCoroutine != null)
        {
            StopCoroutine(rearmCoroutine);
            rearmCoroutine = null;
        }

        lockedPlayer = null;
        curState = ArenaState.Idle;
    }

    #endregion


    #region Alert

    private void FixedUpdate()
    {
        if (curState == ArenaState.Locked)
            AlertInside();
    }

    /// <summary>Alerts every alertable scene object whose center is inside the barrier walls to the player's position.</summary>
    private void AlertInside()
    {
        if (lockedPlayer == null)
            return;

        Bounds area = WallBounds();
        Vector3 playerPosition = lockedPlayer.Bounds.center;
        int count = Physics.OverlapBoxNonAlloc(area.center, area.extents, alertHits, Quaternion.identity, alertMask, QueryTriggerInteraction.Ignore);

        alertTargets.Clear();

        for (int i = 0; i < count; i++)
        {
            Rigidbody body = alertHits[i].attachedRigidbody;

            if (body == null || !body.TryGetComponent(out IAlertable alertable) || !alertTargets.Add(alertable))
                continue;

            if (!body.TryGetComponent(out ISceneObject sceneObject) || !ContainsXY(area, sceneObject.Bounds.center))
                continue;

            alertable.Alert(playerPosition, true);
        }
    }

    /// <summary>Alerts a newly spawned instance to the player's position while locked.</summary>
    private void OnSpawned(SceneObject instance)
    {
        if (curState != ArenaState.Locked || lockedPlayer == null)
            return;

        if (instance.TryGetComponent(out IAlertable alertable))
            alertable.Alert(lockedPlayer.Bounds.center, true);
    }

    /// <summary>The trigger bounds expanded by the barrier padding, with at least the minimum alert depth.</summary>
    private Bounds WallBounds()
    {
        Bounds area = trigger.bounds;
        float padding = barrier != null ? barrier.Padding : 0f;

        area.size = new Vector3(area.size.x + padding * 2f, area.size.y + padding * 2f, Mathf.Max(area.size.z, MinAlertDepth));

        return area;
    }

    #endregion


    #region Debug

    private void OnDrawGizmos()
    {
        BoxCollider box = trigger != null ? trigger : GetComponent<BoxCollider>();
        if (box == null)
            return;

        Bounds area = box.bounds;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(area.center, new Vector3(area.size.x, area.size.y, 0f));

        if (barrier == null)
            return;

        float padding = barrier.Padding;
        float thickness = barrier.Thickness;

        Rect inner = Rect.MinMaxRect(area.min.x - padding, area.min.y - padding, area.max.x + padding, area.max.y + padding);
        float z = area.center.z;

        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireCube(new Vector3(inner.xMin - thickness * 0.5f, inner.center.y, z), new Vector3(thickness, inner.height + thickness * 2f, 0f));
        Gizmos.DrawWireCube(new Vector3(inner.xMax + thickness * 0.5f, inner.center.y, z), new Vector3(thickness, inner.height + thickness * 2f, 0f));
        Gizmos.DrawWireCube(new Vector3(inner.center.x, inner.yMax + thickness * 0.5f, z), new Vector3(inner.width + thickness * 2f, thickness, 0f));
    }

    #endregion
}
