using UnityEngine;

/// <summary>Reports collisions on one arena barrier wall to its ArenaBarrier.</summary>
public class ArenaBarrierWall : MonoBehaviour
{
    private ArenaBarrier barrier;

    /// <summary>Unit normal of the wall's inner face, pointing into the arena.</summary>
    public Vector3 InwardNormal { get; private set; }

    public void Initialize(ArenaBarrier owner, Vector3 inwardNormal)
    {
        barrier = owner;
        InwardNormal = inwardNormal;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (barrier != null)
            barrier.ReportContact(this, collision);
    }
}
