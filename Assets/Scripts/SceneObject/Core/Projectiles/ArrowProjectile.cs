using UnityEngine;

/// <summary>A projectile that points its local X axis along its velocity.</summary>
public class ArrowProjectile : Projectile
{
    private void Start()
    {
        AlignToVelocity();
    }

    protected override void FixedUpdate()
    {
        base.FixedUpdate();
        AlignToVelocity();
    }

    /// <summary>Rotates around Z so local X points along the velocity. Holds the rotation when not moving.</summary>
    private void AlignToVelocity()
    {
        Vector3 velocity = rb.linearVelocity;

        if (velocity.sqrMagnitude < 0.0001f)
            return;

        float angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
        rb.rotation = Quaternion.Euler(0f, 0f, angle);
        transform.rotation = rb.rotation;
    }
}
