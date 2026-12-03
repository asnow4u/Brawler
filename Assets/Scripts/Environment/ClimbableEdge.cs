using UnityEngine;

//NOTE: Line the gameobject's position with the corner of the edge

/// <summary>
/// Marks a ledge corner of its parent platform as climbable. The lip is the platform's top corner on the
/// edge's side, and the outward direction points away from the platform.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class ClimbableEdge : MonoBehaviour
{   
    private bool isRight;
    private Collider platform;

    public bool IsRight => isRight;

    /// <summary>1 when the edge is on the platform's right side, -1 on its left.</summary>
    public int OutwardDirection => isRight ? 1 : -1;

    /// <summary>World X of the platform's top corner on this side.</summary>
    public float LipX => platform != null ? (isRight ? platform.bounds.max.x : platform.bounds.min.x) : transform.position.x;

    /// <summary>World Y of the platform's top.</summary>
    public float LipY => platform != null ? platform.bounds.max.y : transform.position.y;

    private void Awake()
    {
        Collider collider = GetComponent<BoxCollider>();
        collider.isTrigger = true;

        isRight = transform.parent.transform.position.x < transform.position.x;
        platform = transform.parent.GetComponent<Collider>();
    }
}
