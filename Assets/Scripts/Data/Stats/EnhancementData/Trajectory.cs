using System;
using UnityEngine;

/// <summary>
/// How a spawned object flies. Holds a launch angle per attack slot, authored facing right, its speed,
/// lifetime, targeting assist and gravity. Zero gravity flies in a straight line.
/// </summary>
[Serializable]
public class Trajectory
{
    [Header("Launch Angles")]
    [Tooltip("Launch angles in degrees, authored facing right." +
        "\n 0 is forward," +
        "\n 90 is up," +
        "\n 270 is down")]
    public float UpTiltAngle = 90f;
    public float DownTiltAngle = 0f;
    public float ForwardTiltAngle = 0f;
    public float UpAirAngle = 90f;
    public float DownAirAngle = 270f;
    public float ForwardAirAngle = 0f;

    [Header("Flight")]
    [Tooltip("Launch speed in world units per second.")]
    public float Speed = 12f;

    [Tooltip("Time in seconds before the spawned object is removed.")]
    public float Lifetime = 3f;

    [Tooltip("Downward acceleration in world units per second squared. 0 flies in a straight line.")]
    public float Gravity = 0f;

    [Header("Targeting Assist")]
    [Tooltip("Distance in world units within which a target is used to aim the spawned object.")]
    public float AssistRange = 10f;

    [Tooltip("Largest adjustment in degrees the assist can make to a launch angle.")]
    public float AssistMaxCorrection = 15f;


    /// <summary>Launch angle for an attack state, passed as its AttackState value. Zero for no attack.</summary>
    public float GetAngle(int attackState)
    {
        switch (attackState)
        {
            case 0: return UpTiltAngle;
            case 1: return DownTiltAngle;
            case 2: return ForwardTiltAngle;
            case 3: return UpAirAngle;
            case 4: return DownAirAngle;
            case 5: return ForwardAirAngle;
            default: return 0f;
        }
    }

    /// <summary>
    /// Launch angles in degrees, 0 being right and 90 up, that reach an offset from the launch point at
    /// a speed: the low and high arcs under gravity, or the direct angle twice with no gravity. False
    /// when the offset is out of reach.
    /// </summary>
    public bool TrySolveAngles(Vector3 offset, float speed, out float lowAngle, out float highAngle)
    {
        float dx = Mathf.Abs(offset.x);

        if (Gravity <= 0f || dx < 0.01f)
        {
            lowAngle = highAngle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
            return true;
        }

        float speedSquared = speed * speed;
        float discriminant = speedSquared * speedSquared - Gravity * (Gravity * dx * dx + 2f * offset.y * speedSquared);

        if (discriminant < 0f)
        {
            lowAngle = highAngle = 0f;
            return false;
        }

        float root = Mathf.Sqrt(discriminant);
        float low = Mathf.Atan((speedSquared - root) / (Gravity * dx)) * Mathf.Rad2Deg;
        float high = Mathf.Atan((speedSquared + root) / (Gravity * dx)) * Mathf.Rad2Deg;

        // Angles above are for a target to the right; mirrored for a target to the left.
        bool toRight = offset.x >= 0f;
        lowAngle = toRight ? low : 180f - low;
        highAngle = toRight ? high : 180f - high;
        return true;
    }

    /// <summary>Position relative to the launch point after a time, launched at an angle in degrees and a speed.</summary>
    public Vector3 OffsetAt(float angle, float speed, float time)
    {
        float radians = angle * Mathf.Deg2Rad;
        Vector3 launch = new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f) * speed * time;

        return launch + Vector3.down * (0.5f * Gravity * time * time);
    }

    /// <summary>
    /// Whether a launch from the origin at an angle and speed passes nothing on the mask before reaching
    /// the target's horizontal position. Traced as a sphere of the given radius in the given number of
    /// segments.
    /// </summary>
    public bool IsFlightClear(Vector3 origin, Vector3 target, float angle, float speed, LayerMask blockingMask, float radius, int segments = 12)
    {
        float radians = angle * Mathf.Deg2Rad;
        float horizontalSpeed = Mathf.Abs(Mathf.Cos(radians)) * speed;

        float duration = horizontalSpeed > 0.01f
            ? Mathf.Abs(target.x - origin.x) / horizontalSpeed
            : Mathf.Abs(target.y - origin.y) / Mathf.Max(0.01f, speed);

        Vector3 previous = origin;

        for (int i = 1; i <= segments; i++)
        {
            Vector3 point = origin + OffsetAt(angle, speed, duration * i / segments);
            Vector3 segment = point - previous;

            if (segment.sqrMagnitude > 0f &&
                Physics.SphereCast(previous, radius, segment.normalized, out _, segment.magnitude, blockingMask, QueryTriggerInteraction.Ignore))
                return false;

            previous = point;
        }

        return true;
    }
}
