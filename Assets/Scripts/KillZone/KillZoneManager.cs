using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Places Left, Right, Bottom and optional Top kill zones a margin outside the camera view on the Z = 0 plane.
/// Kills an object past a zone while its hitstun is in Launch or Travel. Kills any object that falls
/// below the bottom of the level bounds, hit or not. A respawnable object is moved to the player respawn
/// point instead of being destroyed.
/// </summary>
public class KillZoneManager : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Camera the zones follow. Uses the main camera when empty.")]
    [SerializeField] private Camera viewCamera;
    [Tooltip("Camera confiner bounds. Its bottom edge is the level bottom.")]
    [SerializeField] private PolygonCollider2D levelBounds;
    [Tooltip("Where a respawnable object is moved when killed. Respawnable objects are destroyed when empty.")]
    [SerializeField] private Transform playerRespawnPoint;

    [Header("Margins")]
    [Tooltip("Distance outside the left of the view, in world units.")]
    [SerializeField] private float leftMargin = 1.5f;
    [Tooltip("Distance outside the right of the view, in world units.")]
    [SerializeField] private float rightMargin = 1.5f;
    [Tooltip("Distance outside the bottom of the view and below the level bottom, in world units.")]
    [SerializeField] private float bottomMargin = 1.5f;
    [Tooltip("Distance outside the top of the view, in world units.")]
    [SerializeField] private float topMargin = 1.5f;

    [Header("Top Zone")]
    [Tooltip("Whether launched objects past the top zone are killed. Forced kills use the top zone either way.")]
    [SerializeField] private bool topZoneEnabled = false;

    [Header("Forced Kill")]
    [Tooltip("Distance past the zone a forced kill places the object, in world units.")]
    [SerializeField] private float forcedKillOvershoot = 0.5f;

    private static readonly Plane GamePlane = new Plane(Vector3.forward, Vector3.zero);
    private static readonly Vector2[] ViewportCorners = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };

    private readonly Dictionary<IKillable, ISOHurtBoxHandler> hurtBoxHandlers = new Dictionary<IKillable, ISOHurtBoxHandler>();
    private readonly HashSet<IKillable> killed = new HashSet<IKillable>();

    /// <summary>Fires once per kill, right after the object is killed. Fires before a respawnable object is moved.</summary>
    public event Action<IKillable, KillZoneSide> KilledEvent;

    /// <summary>Visible camera area on the Z = 0 plane, without margins. Valid while HasView is true.</summary>
    public Rect ViewRect { get; private set; }

    /// <summary>Whether ViewRect and the zones were set on the last FixedUpdate.</summary>
    public bool HasView => hasZones;

    /// <summary>The Y below which any object is killed. False when there are no level bounds.</summary>
    public bool TryGetLevelBottom(out float y)
    {
        y = levelBounds != null ? levelBounds.bounds.min.y - bottomMargin : 0f;
        return levelBounds != null;
    }

    private float leftX;
    private float rightX;
    private float topY;
    private float viewTopY;
    private float bottomY;
    private float levelBottomY;
    private bool hasZones;


    #region Initialize

    private void Awake()
    {
        if (viewCamera == null)
            viewCamera = Camera.main;

        if (viewCamera == null)
            Debug.LogError("KillZoneManager needs a camera.", gameObject);

        if (levelBounds == null)
            Debug.LogWarning("KillZoneManager has no level bounds. Falls without a hit will not kill.", gameObject);

        if (playerRespawnPoint == null)
            Debug.LogWarning("KillZoneManager has no player respawn point. A killed player is destroyed.", gameObject);

        KillableRegistry.UnregisteredEvent += OnKillableUnregistered;
    }

    private void OnDestroy()
    {
        KillableRegistry.UnregisteredEvent -= OnKillableUnregistered;
    }

    private void OnKillableUnregistered(IKillable killable)
    {
        hurtBoxHandlers.Remove(killable);
        killed.Remove(killable);
    }

    #endregion


    #region Kill Check

    private void FixedUpdate()
    {
        hasZones = TryUpdateZones();

        if (!hasZones)
            return;

        IReadOnlyList<IKillable> killables = KillableRegistry.Killables;

        for (int i = killables.Count - 1; i >= 0; i--)
        {
            IKillable killable = killables[i];

            if (killed.Contains(killable) || !TryGetKillSide(killable, out KillZoneSide side))
                continue;

            ApplyKill(killable, side);
        }
    }

    /// <summary>The side the object passed, when it is in Launch or Travel past a zone or below the level bottom.</summary>
    private bool TryGetKillSide(IKillable killable, out KillZoneSide side)
    {
        Vector3 center = killable.Bounds.center;

        if (levelBounds != null && center.y < levelBottomY)
        {
            side = KillZoneSide.Bottom;
            return true;
        }

        side = default;

        if (!IsLaunched(killable))
            return false;

        if (center.x < leftX)
            side = KillZoneSide.Left;
        else if (center.x > rightX)
            side = KillZoneSide.Right;
        else if (center.y < bottomY)
            side = KillZoneSide.Bottom;
        else if (topZoneEnabled && center.y > topY)
            side = KillZoneSide.Top;
        else
            return false;

        return true;
    }

    private bool IsLaunched(IKillable killable)
    {
        if (!hurtBoxHandlers.TryGetValue(killable, out ISOHurtBoxHandler hurtBoxHandler))
        {
            hurtBoxHandler = killable is Component component ? component.GetComponent<ISOHurtBoxHandler>() : null;
            hurtBoxHandlers[killable] = hurtBoxHandler;
        }

        if (hurtBoxHandler == null)
            return false;

        HitStunState state = hurtBoxHandler.CurHitStunState;
        return state == HitStunState.Launch || state == HitStunState.Travel;
    }

    /// <summary>Respawns a respawnable object when a respawn point is set, otherwise kills it once. Fires KilledEvent.</summary>
    private void ApplyKill(IKillable killable, KillZoneSide side)
    {
        if (killable is IRespawnable respawnable && playerRespawnPoint != null)
        {
            KilledEvent?.Invoke(killable, side);
            respawnable.Respawn(playerRespawnPoint.position);
            return;
        }

        killed.Add(killable);
        killable.Kill(side);
        KilledEvent?.Invoke(killable, side);
    }

    #endregion


    #region Forced Kill

    /// <summary>
    /// Moves the object along the direction to just past the Left, Right, Bottom or Top zone it would cross first,
    /// then kills it there.
    /// </summary>
    public void ForceKill(IKillable killable, Vector3 direction)
    {
        if (killable == null || killed.Contains(killable))
            return;

        Vector2 origin = killable.Bounds.center;
        Vector2 dir = new Vector2(direction.x, direction.y);

        if (!hasZones || dir.sqrMagnitude < 1e-6f)
        {
            ApplyKill(killable, SideFromDirection(dir));
            return;
        }

        KillZoneSide side = GetExitPoint(origin, dir.normalized, out Vector2 exitPoint);
        MoveCenterTo(killable, exitPoint);
        ApplyKill(killable, side);
    }

    /// <summary>The first zone the ray from origin crosses, and the point the overshoot past it.</summary>
    private KillZoneSide GetExitPoint(Vector2 origin, Vector2 dir, out Vector2 exitPoint)
    {
        float tx = float.MaxValue;
        float ty = float.MaxValue;

        if (dir.x > 0f)
            tx = (rightX - origin.x) / dir.x;
        else if (dir.x < 0f)
            tx = (leftX - origin.x) / dir.x;

        if (dir.y > 0f)
            ty = (topY - origin.y) / dir.y;
        else if (dir.y < 0f)
            ty = (bottomY - origin.y) / dir.y;

        KillZoneSide side;
        float t;

        if (tx <= ty)
        {
            t = tx;
            side = dir.x > 0f ? KillZoneSide.Right : KillZoneSide.Left;
        }
        else
        {
            t = ty;
            side = dir.y > 0f ? KillZoneSide.Top : KillZoneSide.Bottom;
        }

        t = Mathf.Max(t, 0f) + forcedKillOvershoot;
        exitPoint = origin + dir * t;
        return side;
    }

    private static KillZoneSide SideFromDirection(Vector2 dir)
    {
        if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.y))
            return dir.x >= 0f ? KillZoneSide.Right : KillZoneSide.Left;

        return dir.y >= 0f ? KillZoneSide.Top : KillZoneSide.Bottom;
    }

    /// <summary>Moves the object so its bounds center sits on the point, keeping its Z, and syncs physics so its bounds update.</summary>
    private static void MoveCenterTo(IKillable killable, Vector2 point)
    {
        if (killable is not Component component)
            return;

        Transform target = component.transform;
        Vector3 offset = target.position - killable.Bounds.center;
        Vector3 position = new Vector3(point.x + offset.x, point.y + offset.y, target.position.z);

        Rigidbody body = component.GetComponent<Rigidbody>();
        if (body != null)
            body.position = position;

        target.position = position;
        Physics.SyncTransforms();
    }

    #endregion


    #region Zones

    /// <summary>Sets the zones from where the view corners meet the Z = 0 plane, and the level bottom.</summary>
    private bool TryUpdateZones()
    {
        if (viewCamera == null)
            return false;

        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);

        foreach (Vector2 corner in ViewportCorners)
        {
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(corner.x, corner.y, 0f));

            if (!GamePlane.Raycast(ray, out float enter))
                return false;

            Vector2 point = ray.GetPoint(enter);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        ViewRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);

        leftX = min.x - leftMargin;
        rightX = max.x + rightMargin;
        viewTopY = max.y;
        topY = max.y + topMargin;
        bottomY = min.y - bottomMargin;

        if (levelBounds != null)
            levelBottomY = levelBounds.bounds.min.y - bottomMargin;

        return true;
    }

    #endregion


    #region Debug

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying || !hasZones)
            return;

        Gizmos.color = Color.red;
        Gizmos.DrawLine(new Vector3(leftX, bottomY, 0f), new Vector3(leftX, viewTopY, 0f));
        Gizmos.DrawLine(new Vector3(rightX, bottomY, 0f), new Vector3(rightX, viewTopY, 0f));
        Gizmos.DrawLine(new Vector3(leftX, bottomY, 0f), new Vector3(rightX, bottomY, 0f));

        Gizmos.color = topZoneEnabled ? Color.red : new Color(1f, 0f, 0f, 0.3f);
        Gizmos.DrawLine(new Vector3(leftX, topY, 0f), new Vector3(rightX, topY, 0f));

        if (levelBounds == null)
            return;

        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(new Vector3(leftX, levelBottomY, 0f), new Vector3(rightX, levelBottomY, 0f));
    }

    #endregion
}
