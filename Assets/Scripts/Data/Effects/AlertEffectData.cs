using UnityEngine;

[CreateAssetMenu(fileName = "Alert", menuName = "ScriptableObjects/SceneObject/Effects/Alert")]
public class AlertEffectData : EffectData
{
    [Tooltip("Marker shown above the object when it becomes alert. Built facing the camera; its root scale is the world scale it shows at.")]
    public Transform Prefab;

    [Tooltip("World units between the top of the Bounds and the marker's pivot.")]
    public float HeightOffset = 0.4f;

    [Header("Timing")]
    [Tooltip("Seconds to grow from nothing to Pop Scale.")]
    public float PopInTime = 0.08f;
    [Tooltip("Scale multiplier reached at the end of the pop in.")]
    public float PopScale = 1.4f;
    [Tooltip("Seconds to settle from Pop Scale to full size.")]
    public float SettleTime = 0.08f;
    [Tooltip("Seconds held at full size.")]
    public float HoldTime = 0.6f;
    [Tooltip("Seconds to shrink to nothing.")]
    public float ShrinkTime = 0.1f;
}
