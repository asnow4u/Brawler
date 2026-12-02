using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Spawns instances of a SceneObject prefab at its own position, keeping up to Max Active alive at once.
/// Spawns a replacement after the respawn delay when the KillZoneManager kills one of its instances, until
/// Max Deployed instances have been spawned. Starts on Start when Auto Start is on, otherwise on Begin.
/// </summary>
public class Spawner : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private KillZoneManager killZoneManager;

    [Header("Spawn")]
    [SerializeField] private SceneObject prefab;
    [Tooltip("Instances alive at once.")]
    [FormerlySerializedAs("instanceCount")]
    [Min(0)]
    [SerializeField] private int maxActive = 1;
    [Tooltip("Total instances spawned before the spawner stops. 0 spawns without limit.")]
    [Min(0)]
    [SerializeField] private int maxDeployed = 0;
    [Tooltip("Time between a kill and its replacement spawning, in seconds.")]
    [Min(0f)]
    [SerializeField] private float respawnDelay = 1f;
    [Tooltip("Begins spawning on Start. When off, spawning waits for Begin.")]
    [SerializeField] private bool autoStart = true;

    private readonly Dictionary<Guid, SceneObject> instances = new Dictionary<Guid, SceneObject>();
    private int pendingSpawns;
    private int deployedCount;
    private bool isRunning;
    private bool hasCleared;

    /// <summary>Fires once Max Deployed instances have been spawned and all of them have been killed.</summary>
    public event Action<Spawner> ClearedEvent;

    /// <summary>Fires with each new instance right after it is spawned.</summary>
    public event Action<SceneObject> SpawnedEvent;

    public bool AutoStart => autoStart;
    public int MaxDeployed => maxDeployed;

    /// <summary>Whether Max Deployed instances have been spawned and all of them have been killed.</summary>
    public bool IsCleared => hasCleared;

    private bool CanDeploy => maxDeployed == 0 || deployedCount + pendingSpawns < maxDeployed;


    #region Initialize

    private void Awake()
    {
        if (prefab == null)
            Debug.LogError("Spawner needs a prefab.", gameObject);

        if (killZoneManager == null)
            Debug.LogError("Spawner needs a KillZoneManager.", gameObject);
        else
            killZoneManager.KilledEvent += OnKilled;
    }

    private void Start()
    {
        if (autoStart)
            Begin();
    }

    private void OnDestroy()
    {
        if (killZoneManager != null)
            killZoneManager.KilledEvent -= OnKilled;
    }

    #endregion


    #region Control

    /// <summary>Starts spawning, filling up to Max Active immediately.</summary>
    public void Begin()
    {
        if (isRunning)
            return;

        isRunning = true;

        while (instances.Count < maxActive && CanDeploy)
            Spawn();

        TryClear();
    }

    /// <summary>Stops spawning, destroys all live instances without a kill, and clears the deploy count.</summary>
    public void ResetSpawner()
    {
        isRunning = false;
        hasCleared = false;
        deployedCount = 0;

        StopAllCoroutines();
        pendingSpawns = 0;

        foreach (SceneObject instance in instances.Values)
        {
            if (instance != null)
                Destroy(instance.gameObject);
        }

        instances.Clear();
    }

    #endregion


    #region Spawn

    private void OnKilled(IKillable killable, KillZoneSide side)
    {
        if (!instances.Remove(killable.UniqueID))
            return;

        if (isRunning && CanDeploy)
        {
            pendingSpawns++;
            StartCoroutine(RespawnAfterDelay());
        }

        TryClear();
    }

    private IEnumerator RespawnAfterDelay()
    {
        if (respawnDelay > 0f)
            yield return new WaitForSeconds(respawnDelay);

        pendingSpawns--;
        Spawn();
    }

    /// <summary>Instantiates the prefab at the spawner's position and records it.</summary>
    private void Spawn()
    {
        if (prefab == null)
            return;

        SceneObject instance = Instantiate(prefab, transform.position, prefab.transform.rotation);
        instances.Add(instance.UniqueID, instance);
        deployedCount++;

        SpawnedEvent?.Invoke(instance);
    }

    /// <summary>Fires ClearedEvent once Max Deployed instances have been spawned and none are alive or pending.</summary>
    private void TryClear()
    {
        if (hasCleared || !isRunning || maxDeployed == 0)
            return;

        if (deployedCount < maxDeployed || instances.Count > 0 || pendingSpawns > 0)
            return;

        hasCleared = true;
        ClearedEvent?.Invoke(this);
    }

    #endregion
}
