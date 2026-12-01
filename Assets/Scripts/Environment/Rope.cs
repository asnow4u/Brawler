using UnityEngine;

/// <summary>A climbable vertical rope. The trigger collider's bounds define the rope's X position, top and bottom.</summary>
[RequireComponent(typeof(BoxCollider))]
public class Rope : MonoBehaviour
{
    [Tooltip("Width and depth of the climbable trigger when sized by Initialize, in world units.")]
    [SerializeField] private float width = 0.5f;

    [Tooltip("Optional Unity Cylinder primitive child sized to match the trigger by Initialize.")]
    [SerializeField] private Transform visual;

    private BoxCollider col;

    public float X => col.bounds.center.x;
    public float Top => col.bounds.max.y;
    public float Bottom => col.bounds.min.y;

    private void Awake()
    {
        col = GetComponent<BoxCollider>();
        col.isTrigger = true;
    }

    /// <summary>Places the rope's top at the anchor and stretches the trigger and visual down to the bottom Y.</summary>
    public void Initialize(Vector3 anchor, float bottomY)
    {
        float length = Mathf.Max(0f, anchor.y - bottomY);

        transform.SetPositionAndRotation(anchor, Quaternion.identity);
        transform.localScale = Vector3.one;

        col.center = new Vector3(0f, -length * 0.5f, 0f);
        col.size = new Vector3(width, length, width);

        if (visual == null)
            return;

        visual.localPosition = new Vector3(0f, -length * 0.5f, 0f);
        visual.localRotation = Quaternion.identity;
        visual.localScale = new Vector3(width, length * 0.5f, width);
    }
}
