using System;
using UnityEngine;

public enum SurfaceType
{
    Ground,
    Wall,
    Ceiling
}

public enum ImpactResult
{
    Bounce,
    Splat,
    Tech
}

/// <summary>An environment contact made while in hitstun.</summary>
public struct ImpactData
{
    public Vector3 Point;
    public Vector3 Normal;
    public float Speed;
    public SurfaceType Surface;
    public ImpactResult Result;

    public ImpactData(Vector3 point, Vector3 normal, float speed, SurfaceType surface, ImpactResult result)
    {
        Point = point;
        Normal = normal;
        Speed = speed;
        Surface = surface;
        Result = result;
    }
}

/// <summary>Reports environment contacts made while in hitstun.</summary>
public interface IEnvironmentImpact
{
    public event Action<ImpactData> ImpactEvent;
}

/// <summary>Asked before a hitstun environment contact bounces. Returning true stops the object and skips the bounce.</summary>
public interface IBounceInterceptor
{
    /// <summary>Seconds after a contact during which the contact can still be intercepted.</summary>
    public float TechWindowAfter { get; }

    public bool TryInterceptBounce(ImpactData impact);
}
