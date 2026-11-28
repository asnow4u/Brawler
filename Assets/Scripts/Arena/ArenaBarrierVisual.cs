using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Camera-facing bands over the barrier's left, right and top walls. On RaisedEvent the bands are laid out on
/// the wall bounds and the triangles flip in, sweeping up the side walls and then across the top from both ends.
/// On LoweredEvent the triangles shrink and fade out, then the bands are hidden. On BouncedEvent the triangles
/// near the point flash and a ripple spreads outward, scaled by impact speed. On PassedThroughEvent a hole opens
/// at the point and reseals, with a stronger flash and ripple, and the shard prefab plays there. Animation runs
/// through one MaterialPropertyBlock set on each band, so the material asset is shared.
/// </summary>
[RequireComponent(typeof(ArenaBarrier))]
public class ArenaBarrierVisual : MonoBehaviour
{
    private enum VisualState { Hidden, Raising, Shown, Lowering }

    [Header("References")]
    [Tooltip("Material using the LoneWolf/ArenaBarrier shader. Holds the look.")]
    [SerializeField] private Material material;
    [Tooltip("Raise and lower timing.")]
    [SerializeField] private ArenaBarrierVisualData data;

    [Header("State")]
    [SerializeField] private VisualState curState = VisualState.Hidden;

    private const string VisualName = "Visual";

    private static readonly int RaiseTimingId = Shader.PropertyToID("_RaiseTiming");
    private static readonly int LowerTimingId = Shader.PropertyToID("_LowerTiming");
    private static readonly int SweepId = Shader.PropertyToID("_Sweep");
    private static readonly int SweepLengthId = Shader.PropertyToID("_SweepLength");
    private static readonly int HoleTimingId = Shader.PropertyToID("_HoleTiming");
    private static readonly int ImpactPointsId = Shader.PropertyToID("_ImpactPoints");
    private static readonly int ImpactFlashId = Shader.PropertyToID("_ImpactFlash");
    private static readonly int ImpactRippleId = Shader.PropertyToID("_ImpactRipple");
    private static readonly int HolesId = Shader.PropertyToID("_Holes");

    private const int MaxImpacts = 4;
    private const int MaxHoles = 3;

    private static readonly int[] QuadIndices = { 0, 1, 2, 0, 2, 3 };

    private ArenaBarrier barrier;
    private GameObject visualRoot;
    private MeshRenderer[] renderers;
    private Mesh[] meshes;
    private MaterialPropertyBlock block;
    private readonly Vector3[] corners = new Vector3[4];

    private Vector4 sweep;
    private float sweepLength;
    private float raiseElapsed;
    private float lowerElapsed;
    private float bandZ;

    private readonly Vector4[] impactPoints = new Vector4[MaxImpacts];
    private readonly Vector4[] impactFlash = new Vector4[MaxImpacts];
    private readonly Vector4[] impactRipple = new Vector4[MaxImpacts];
    private readonly float[] impactStarts = new float[MaxImpacts];
    private readonly float[] impactLifetimes = new float[MaxImpacts];
    private readonly bool[] impactActive = new bool[MaxImpacts];

    private readonly Vector4[] holes = new Vector4[MaxHoles];
    private readonly float[] holeStarts = new float[MaxHoles];
    private readonly bool[] holeActive = new bool[MaxHoles];


    #region Initialize

    private void Awake()
    {
        barrier = GetComponent<ArenaBarrier>();
        block = new MaterialPropertyBlock();

        if (material == null)
            Debug.LogError("ArenaBarrierVisual needs a material.", gameObject);

        if (data == null)
            Debug.LogError("ArenaBarrierVisual needs an ArenaBarrierVisualData.", gameObject);

        visualRoot = new GameObject(VisualName);
        visualRoot.layer = gameObject.layer;
        visualRoot.transform.SetParent(transform, false);

        renderers = new MeshRenderer[3];
        meshes = new Mesh[3];
        CreateBand(0, "LeftBand");
        CreateBand(1, "RightBand");
        CreateBand(2, "TopBand");

        visualRoot.SetActive(false);
    }

    private void OnEnable()
    {
        barrier.RaisedEvent += OnRaised;
        barrier.LoweredEvent += OnLowered;
        barrier.BouncedEvent += OnBounced;
        barrier.PassedThroughEvent += OnPassedThrough;
    }

    private void OnDisable()
    {
        barrier.RaisedEvent -= OnRaised;
        barrier.LoweredEvent -= OnLowered;
        barrier.BouncedEvent -= OnBounced;
        barrier.PassedThroughEvent -= OnPassedThrough;
        Hide();
    }

    private void OnDestroy()
    {
        if (meshes == null)
            return;

        foreach (Mesh mesh in meshes)
        {
            if (mesh != null)
                Destroy(mesh);
        }
    }

    /// <summary>A band child of the visual root with its own mesh and a renderer that casts and receives no shadows.</summary>
    private void CreateBand(int index, string bandName)
    {
        GameObject band = new GameObject(bandName);
        band.layer = visualRoot.layer;
        band.transform.SetParent(visualRoot.transform, false);

        Mesh mesh = new Mesh { name = bandName };
        mesh.MarkDynamic();

        band.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer meshRenderer = band.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        renderers[index] = meshRenderer;
        meshes[index] = mesh;
    }

    #endregion


    #region Events

    private void OnRaised()
    {
        if (material == null || data == null)
            return;

        Layout();

        raiseElapsed = 0f;
        lowerElapsed = 0f;
        ClearEffects();
        curState = VisualState.Raising;
        visualRoot.SetActive(true);
        ApplyProperties();
    }

    private void OnLowered()
    {
        if (curState == VisualState.Hidden || data == null)
            return;

        lowerElapsed = 0f;
        curState = VisualState.Lowering;
        ApplyProperties();
    }

    /// <summary>Adds a flash and ripple at the point, scaled by where the speed falls in the impact speed range.</summary>
    private void OnBounced(BarrierImpact impact)
    {
        if (curState == VisualState.Hidden || data == null)
            return;

        float strength = Mathf.InverseLerp(data.MinImpactSpeed, data.MaxImpactSpeed, impact.Speed);

        Vector4 flash = new Vector4(
            Mathf.Lerp(data.FlashBrightnessMin, data.FlashBrightnessMax, strength),
            Mathf.Lerp(data.FlashRadiusMin, data.FlashRadiusMax, strength),
            data.FlashDuration,
            0f);

        Vector4 ripple = new Vector4(
            Mathf.Lerp(data.RippleRadiusMin, data.RippleRadiusMax, strength),
            Mathf.Lerp(data.RippleDurationMin, data.RippleDurationMax, strength),
            data.RippleWidth,
            Mathf.Lerp(data.RippleBrightnessMin, data.RippleBrightnessMax, strength));

        AddImpact(impact.Point, flash, ripple);
        ApplyProperties();
    }

    /// <summary>
    /// Plays the shard prefab at the point. While shown, also adds a hole and a break through flash and ripple there.
    /// </summary>
    private void OnPassedThrough(BarrierImpact impact)
    {
        if (data == null)
            return;

        bool shown = curState != VisualState.Hidden;
        Vector3 point = new Vector3(impact.Point.x, impact.Point.y, shown ? bandZ : impact.Point.z);

        if (data.ShardPrefab != null)
        {
            Quaternion rotation = Quaternion.LookRotation(Vector3.forward, impact.Normal);
            ArenaBarrierShards shards = Instantiate(data.ShardPrefab, point, rotation);
            shards.Play(point, impact.Normal, impact.Direction, data.HoleRadius);
        }

        if (!shown)
            return;

        Vector4 flash = new Vector4(data.BreakFlashBrightness, data.BreakFlashRadius, data.BreakFlashDuration, 0f);
        Vector4 ripple = new Vector4(data.BreakRippleRadius, data.BreakRippleDuration, data.RippleWidth, data.BreakRippleBrightness);

        AddImpact(impact.Point, flash, ripple);
        AddHole(impact.Point, data.HoleRadius);
        ApplyProperties();
    }

    #endregion


    #region Animation

    private void Update()
    {
        if (curState == VisualState.Hidden)
            return;

        bool effectsChanged = UpdateEffects();

        if (curState == VisualState.Raising)
        {
            raiseElapsed += Time.deltaTime;

            if (raiseElapsed >= data.RaiseDuration)
            {
                raiseElapsed = data.RaiseDuration;
                curState = VisualState.Shown;
            }

            ApplyProperties();
        }
        else if (curState == VisualState.Lowering)
        {
            lowerElapsed += Time.deltaTime;

            if (lowerElapsed >= data.LowerDuration)
            {
                Hide();
                return;
            }

            ApplyProperties();
        }
        else if (effectsChanged)
        {
            ApplyProperties();
        }
    }

    private void Hide()
    {
        curState = VisualState.Hidden;
        ClearEffects();

        if (visualRoot != null)
            visualRoot.SetActive(false);
    }

    /// <summary>Writes the raise, lower, sweep, impact and hole values to the property block and sets it on each band.</summary>
    private void ApplyProperties()
    {
        if (data == null)
            return;

        block.SetVector(RaiseTimingId, new Vector4(raiseElapsed, data.RaiseDuration, data.RaiseTriangleDuration, data.RaiseJitter));
        block.SetVector(LowerTimingId, new Vector4(lowerElapsed, data.LowerDuration, data.LowerTriangleDuration, data.LowerJitter));
        block.SetVector(SweepId, sweep);
        block.SetFloat(SweepLengthId, sweepLength);
        block.SetVector(HoleTimingId, new Vector4(data.ResealDuration, data.ResealTriangleDuration, data.ResealJitter, 0f));
        block.SetVectorArray(ImpactPointsId, impactPoints);
        block.SetVectorArray(ImpactFlashId, impactFlash);
        block.SetVectorArray(ImpactRippleId, impactRipple);
        block.SetVectorArray(HolesId, holes);

        foreach (MeshRenderer meshRenderer in renderers)
            meshRenderer.SetPropertyBlock(block);
    }

    #endregion


    #region Impacts

    /// <summary>Stores an impact in a free slot, or in the oldest slot when all are in use.</summary>
    private void AddImpact(Vector3 point, Vector4 flash, Vector4 ripple)
    {
        int slot = FindSlot(impactActive, impactStarts);

        impactPoints[slot] = new Vector4(point.x, point.y, 0f, 0f);
        impactFlash[slot] = flash;
        impactRipple[slot] = ripple;
        impactStarts[slot] = Time.time;
        impactLifetimes[slot] = Mathf.Max(flash.z, ripple.y);
        impactActive[slot] = true;
    }

    /// <summary>Stores a hole in a free slot, or in the oldest slot when all are in use.</summary>
    private void AddHole(Vector3 point, float radius)
    {
        int slot = FindSlot(holeActive, holeStarts);

        holes[slot] = new Vector4(point.x, point.y, 0f, radius);
        holeStarts[slot] = Time.time;
        holeActive[slot] = true;
    }

    /// <summary>The first inactive slot, or the one with the earliest start.</summary>
    private static int FindSlot(bool[] active, float[] starts)
    {
        int oldest = 0;

        for (int i = 0; i < active.Length; i++)
        {
            if (!active[i])
                return i;

            if (starts[i] < starts[oldest])
                oldest = i;
        }

        return oldest;
    }

    /// <summary>
    /// Updates the age of each active impact and hole and empties the ones that have finished. Returns whether any
    /// slot was active.
    /// </summary>
    private bool UpdateEffects()
    {
        if (data == null)
            return false;

        bool changed = false;
        float now = Time.time;

        for (int i = 0; i < MaxImpacts; i++)
        {
            if (!impactActive[i])
                continue;

            float age = now - impactStarts[i];
            changed = true;

            if (age >= impactLifetimes[i])
            {
                impactActive[i] = false;
                impactPoints[i] = Vector4.zero;
                impactFlash[i] = Vector4.zero;
                impactRipple[i] = Vector4.zero;
                continue;
            }

            impactPoints[i].z = age;
        }

        for (int i = 0; i < MaxHoles; i++)
        {
            if (!holeActive[i])
                continue;

            float age = now - holeStarts[i];
            changed = true;

            if (age >= data.ResealDuration)
            {
                holeActive[i] = false;
                holes[i] = Vector4.zero;
                continue;
            }

            holes[i].z = age;
        }

        return changed;
    }

    private void ClearEffects()
    {
        for (int i = 0; i < MaxImpacts; i++)
        {
            impactActive[i] = false;
            impactPoints[i] = Vector4.zero;
            impactFlash[i] = Vector4.zero;
            impactRipple[i] = Vector4.zero;
        }

        for (int i = 0; i < MaxHoles; i++)
        {
            holeActive[i] = false;
            holes[i] = Vector4.zero;
        }
    }

    #endregion


    #region Layout

    /// <summary>
    /// Places the side bands over the full side wall bounds and the top band over the top wall between them,
    /// and sets the sweep path from the same bounds.
    /// </summary>
    private void Layout()
    {
        Bounds left = barrier.LeftWallBounds;
        Bounds right = barrier.RightWallBounds;
        Bounds top = barrier.TopWallBounds;
        float depthOffset = data.DepthOffset;

        SetBand(0, left.min.x, left.min.y, left.max.x, left.max.y, left.center.z + depthOffset);
        SetBand(1, right.min.x, right.min.y, right.max.x, right.max.y, right.center.z + depthOffset);
        SetBand(2, left.max.x, top.min.y, right.min.x, top.max.y, top.center.z + depthOffset);
        bandZ = top.center.z + depthOffset;

        float bottom = Mathf.Min(left.min.y, right.min.y);
        float halfSpan = (right.min.x - left.max.x) * 0.5f;
        float sideHeight = top.min.y - bottom;
        float sideTop = Mathf.Max(left.max.y, right.max.y) - bottom;

        sweep = new Vector4((left.max.x + right.min.x) * 0.5f, halfSpan, bottom, sideHeight);
        sweepLength = Mathf.Max(sideHeight + halfSpan, sideTop);
    }

    /// <summary>Sets a band's mesh to the world rectangle, converted into the visual root's space.</summary>
    private void SetBand(int index, float xMin, float yMin, float xMax, float yMax, float z)
    {
        Transform root = visualRoot.transform;
        corners[0] = root.InverseTransformPoint(new Vector3(xMin, yMin, z));
        corners[1] = root.InverseTransformPoint(new Vector3(xMin, yMax, z));
        corners[2] = root.InverseTransformPoint(new Vector3(xMax, yMax, z));
        corners[3] = root.InverseTransformPoint(new Vector3(xMax, yMin, z));

        Mesh mesh = meshes[index];
        mesh.Clear();
        mesh.vertices = corners;
        mesh.triangles = QuadIndices;
        mesh.RecalculateBounds();
    }

    #endregion
}
