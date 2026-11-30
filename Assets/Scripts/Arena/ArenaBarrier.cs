using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A contact with an arena barrier wall.</summary>
public readonly struct BarrierImpact
{
    /// <summary>World point on the wall's inner face.</summary>
    public readonly Vector3 Point;
    /// <summary>Unit normal of the wall's inner face, pointing into the arena.</summary>
    public readonly Vector3 Normal;
    /// <summary>Unit direction the object was travelling.</summary>
    public readonly Vector3 Direction;
    /// <summary>Speed into the wall, along its outward normal.</summary>
    public readonly float Speed;

    public BarrierImpact(Vector3 point, Vector3 normal, Vector3 direction, float speed)
    {
        Point = point;
        Normal = normal;
        Direction = direction;
        Speed = speed;
    }
}

/// <summary>
/// Left, right and top walls on the Environment layer around an area. Each FixedUpdate, a launched object
/// (hitstun Launch or Travel) inside the walls with at least the pass-through damage, moving into one faster
/// than the pass-through speed along the wall's outward normal, is force killed through it before the physics step. Reports hitstun contacts with
/// the walls and pass-throughs as events.
/// </summary>
public class ArenaBarrier : MonoBehaviour
{
    [Header("Shape")]
    [Tooltip("Distance the inside of the walls sits outside the area, in world units.")]
    [Min(0f)]
    [SerializeField] private float padding = 1f;
    [Tooltip("Wall thickness, in world units.")]
    [Min(0.01f)]
    [SerializeField] private float thickness = 1f;
    [Tooltip("Wall size along Z, in world units.")]
    [Min(0.01f)]
    [SerializeField] private float depth = 4f;

    [Header("Pass Through")]
    [Tooltip("Speed into a wall, along its outward normal, at which a launched object passes through and is killed.")]
    [Min(0f)]
    [SerializeField] private float passThroughSpeed = 20f;
    [Tooltip("Damage taken a launched object needs before it can pass through a wall and be killed.")]
    [Min(0f)]
    [SerializeField] private float passThroughMinDamage = 80f;

    [Header("Bounce")]
    [Tooltip("Minimum speed into a wall, along its normal, for a hitstun contact to fire BouncedEvent.")]
    [Min(0f)]
    [SerializeField] private float minBounceSpeed = 2f;

    private const string WallLayerName = "Environment";
    private const float ContactSkin = 0.05f;

    private readonly Dictionary<IKillable, Rigidbody> bodies = new Dictionary<IKillable, Rigidbody>();
    private readonly Dictionary<IKillable, ISOHurtBoxHandler> hurtBoxHandlers = new Dictionary<IKillable, ISOHurtBoxHandler>();

    private KillZoneManager killZoneManager;
    private BoxCollider leftWall;
    private BoxCollider rightWall;
    private BoxCollider topWall;
    private Rect inner;
    private bool isRaised;

    public float Padding => padding;
    public float Thickness => thickness;
    public bool IsRaised => isRaised;

    /// <summary>Area inside the walls on the XY plane. Valid after the first Raise.</summary>
    public Rect Inner => inner;

    /// <summary>World bounds of each wall. Valid after the first Raise.</summary>
    public Bounds LeftWallBounds { get; private set; }
    public Bounds RightWallBounds { get; private set; }
    public Bounds TopWallBounds { get; private set; }

    /// <summary>Fires after the walls are placed and enabled.</summary>
    public event Action RaisedEvent;

    /// <summary>Fires after the walls are disabled.</summary>
    public event Action LoweredEvent;

    /// <summary>Fires when an object in hitstun hits a wall at or above the minimum bounce speed.</summary>
    public event Action<BarrierImpact> BouncedEvent;

    /// <summary>Fires when a launched object passes through a wall, before it is force killed.</summary>
    public event Action<BarrierImpact> PassedThroughEvent;


    #region Initialize

    private void Awake()
    {
        int wallLayer = LayerMask.NameToLayer(WallLayerName);
        if (wallLayer < 0)
            Debug.LogError($"ArenaBarrier needs a layer named {WallLayerName}.", gameObject);

        leftWall = CreateWall("LeftWall", wallLayer, Vector3.right);
        rightWall = CreateWall("RightWall", wallLayer, Vector3.left);
        topWall = CreateWall("TopWall", wallLayer, Vector3.down);

        KillableRegistry.UnregisteredEvent += OnKillableUnregistered;
    }

    private void OnDestroy()
    {
        KillableRegistry.UnregisteredEvent -= OnKillableUnregistered;
    }

    /// <summary>Sets the KillZoneManager that force kills objects passing through.</summary>
    public void Initialize(KillZoneManager manager)
    {
        killZoneManager = manager;
    }

    /// <summary>An inactive wall child with a box collider that reports its contacts.</summary>
    private BoxCollider CreateWall(string wallName, int layer, Vector3 inwardNormal)
    {
        GameObject wall = new GameObject(wallName);
        wall.transform.SetParent(transform, false);

        if (layer >= 0)
            wall.layer = layer;

        BoxCollider box = wall.AddComponent<BoxCollider>();
        wall.AddComponent<ArenaBarrierWall>().Initialize(this, inwardNormal);

        wall.SetActive(false);
        return box;
    }

    private void OnKillableUnregistered(IKillable killable)
    {
        bodies.Remove(killable);
        hurtBoxHandlers.Remove(killable);
    }

    #endregion


    #region Raise / Lower

    /// <summary>Places the walls the padding outside the area's left, right and top, and enables them.</summary>
    public void Raise(Bounds area)
    {
        inner = Rect.MinMaxRect(area.min.x - padding, area.min.y - padding, area.max.x + padding, area.max.y + padding);

        float z = area.center.z;
        float sideHeight = inner.height + thickness * 2f;
        float topWidth = inner.width + thickness * 2f;

        LeftWallBounds = PlaceWall(leftWall, new Vector3(inner.xMin - thickness * 0.5f, inner.center.y, z), new Vector3(thickness, sideHeight, depth));
        RightWallBounds = PlaceWall(rightWall, new Vector3(inner.xMax + thickness * 0.5f, inner.center.y, z), new Vector3(thickness, sideHeight, depth));
        TopWallBounds = PlaceWall(topWall, new Vector3(inner.center.x, inner.yMax + thickness * 0.5f, z), new Vector3(topWidth, thickness, depth));

        isRaised = true;
        RaisedEvent?.Invoke();
    }

    public void Lower()
    {
        isRaised = false;

        leftWall.gameObject.SetActive(false);
        rightWall.gameObject.SetActive(false);
        topWall.gameObject.SetActive(false);

        LoweredEvent?.Invoke();
    }

    /// <summary>Sets the wall's world center and size, cancelling out the parent's scale. Returns its world bounds.</summary>
    private Bounds PlaceWall(BoxCollider wall, Vector3 center, Vector3 size)
    {
        Transform wallTransform = wall.transform;
        Vector3 parentScale = transform.lossyScale;

        wallTransform.SetPositionAndRotation(center, Quaternion.identity);
        wallTransform.localScale = new Vector3(1f / parentScale.x, 1f / parentScale.y, 1f / parentScale.z);

        wall.center = Vector3.zero;
        wall.size = size;

        wall.gameObject.SetActive(true);
        return new Bounds(center, size);
    }

    #endregion


    #region Bounce

    /// <summary>Fires BouncedEvent for a contact from an object in hitstun moving into the wall at or above the minimum bounce speed.</summary>
    public void ReportContact(ArenaBarrierWall wall, Collision collision)
    {
        if (!isRaised || collision.rigidbody == null || collision.contactCount == 0)
            return;

        ISOHurtBoxHandler hurtBoxHandler = collision.rigidbody.GetComponent<ISOHurtBoxHandler>();
        if (hurtBoxHandler == null || hurtBoxHandler.CurHitStunState == HitStunState.Null)
            return;

        Vector3 normal = wall.InwardNormal;
        float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));
        if (speed < minBounceSpeed)
            return;

        Vector3 point = Vector3.zero;
        for (int i = 0; i < collision.contactCount; i++)
            point += collision.GetContact(i).point;

        point /= collision.contactCount;

        BouncedEvent?.Invoke(new BarrierImpact(point, normal, -normal, speed));
    }

    #endregion


    #region Pass Through

    private void FixedUpdate()
    {
        if (!isRaised || killZoneManager == null)
            return;

        float deltaTime = Time.fixedDeltaTime;
        IReadOnlyList<IKillable> killables = KillableRegistry.Killables;

        for (int i = killables.Count - 1; i >= 0; i--)
        {
            if (!isRaised)
                return;

            if (i >= killables.Count)
                continue;

            IKillable killable = killables[i];

            if (!IsLaunched(killable) || !HasPassThroughDamage(killable) || !TryGetBody(killable, out Rigidbody body))
                continue;

            Bounds bounds = killable.Bounds;
            if (!inner.Contains(bounds.center))
                continue;

            Vector3 velocity = body.linearVelocity;

            if (TryGetPassThrough(bounds, velocity, deltaTime, out BarrierImpact impact))
            {
                PassedThroughEvent?.Invoke(impact);
                killZoneManager.ForceKill(killable, velocity);
            }
        }
    }

    /// <summary>
    /// Whether the object reaches a wall within the step while moving into it at or above the pass-through speed.
    /// The impact point is where the bounds center's path meets the wall's inner face.
    /// </summary>
    private bool TryGetPassThrough(Bounds bounds, Vector3 velocity, float deltaTime, out BarrierImpact impact)
    {
        Vector3 direction = velocity.normalized;
        Vector3 center = bounds.center;

        if (velocity.x <= -passThroughSpeed && bounds.min.x + velocity.x * deltaTime <= inner.xMin + ContactSkin)
        {
            impact = new BarrierImpact(PointOnSide(center, velocity, inner.xMin), Vector3.right, direction, -velocity.x);
            return true;
        }

        if (velocity.x >= passThroughSpeed && bounds.max.x + velocity.x * deltaTime >= inner.xMax - ContactSkin)
        {
            impact = new BarrierImpact(PointOnSide(center, velocity, inner.xMax), Vector3.left, direction, velocity.x);
            return true;
        }

        if (velocity.y >= passThroughSpeed && bounds.max.y + velocity.y * deltaTime >= inner.yMax - ContactSkin)
        {
            impact = new BarrierImpact(PointOnTop(center, velocity, inner.yMax), Vector3.down, direction, velocity.y);
            return true;
        }

        impact = default;
        return false;
    }

    /// <summary>Where the path from center meets the side wall face at x, with y clamped to the wall.</summary>
    private Vector3 PointOnSide(Vector3 center, Vector3 velocity, float x)
    {
        float t = (x - center.x) / velocity.x;
        float y = Mathf.Clamp(center.y + velocity.y * t, inner.yMin, inner.yMax);
        return new Vector3(x, y, center.z);
    }

    /// <summary>Where the path from center meets the top wall face at y, with x clamped to the wall.</summary>
    private Vector3 PointOnTop(Vector3 center, Vector3 velocity, float y)
    {
        float t = (y - center.y) / velocity.y;
        float x = Mathf.Clamp(center.x + velocity.x * t, inner.xMin, inner.xMax);
        return new Vector3(x, y, center.z);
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

    /// <summary>Whether the object's damage taken is at or above the pass-through damage. Called after IsLaunched.</summary>
    private bool HasPassThroughDamage(IKillable killable)
    {
        return hurtBoxHandlers.TryGetValue(killable, out ISOHurtBoxHandler hurtBoxHandler)
            && hurtBoxHandler != null
            && hurtBoxHandler.DamageTaken >= passThroughMinDamage;
    }

    private bool TryGetBody(IKillable killable, out Rigidbody body)
    {
        if (!bodies.TryGetValue(killable, out body))
        {
            body = killable is Component component ? component.GetComponent<Rigidbody>() : null;
            bodies[killable] = body;
        }

        return body != null;
    }

    #endregion
}
