using UnityEngine;

/// <summary>A climbable rope. Initialize sizes the trigger and visual from an anchor down to a bottom height.</summary>
public class Rope : Climbable
{
    [Tooltip("Width and depth of the climbable trigger when sized by Initialize, in world units.")]
    [SerializeField] private float width = 0.5f;

    [Tooltip("Optional Unity Cylinder primitive child sized to match the trigger by Initialize.")]
    [SerializeField] private Transform visual;


    /// <summary>Places the rope's top at the anchor and stretches the trigger and visual down to the bottom Y.</summary>
    public void Initialize(Vector3 anchor, float bottomY)
    {
        float length = Mathf.Max(0f, anchor.y - bottomY);

        transform.SetPositionAndRotation(anchor, Quaternion.identity);
        transform.localScale = Vector3.one;

        Box.center = new Vector3(0f, -length * 0.5f, 0f);
        Box.size = new Vector3(width, length, width);

        if (visual != null)
        {
            visual.localPosition = new Vector3(0f, -length * 0.5f, 0f);
            visual.localRotation = Quaternion.identity;
            visual.localScale = new Vector3(width, length * 0.5f, width);
        }

        NotifyChanged();
    }
}
