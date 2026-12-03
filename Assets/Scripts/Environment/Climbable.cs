using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A vertical object that can be climbed. The trigger box defines its X position, top and bottom. Every
/// enabled climbable is listed in Active, and EnabledEvent, DisabledEvent and ChangedEvent are raised as
/// climbables appear, disappear or change shape.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public abstract class Climbable : MonoBehaviour
{
    private static readonly List<Climbable> active = new List<Climbable>();

    public static IReadOnlyList<Climbable> Active => active;

    public static event Action<Climbable> EnabledEvent;
    public static event Action<Climbable> DisabledEvent;
    public static event Action<Climbable> ChangedEvent;

    private BoxCollider box;

    protected BoxCollider Box => box != null ? box : box = GetComponent<BoxCollider>();

    /// <summary>World X of the trigger's center.</summary>
    public float X => WorldCenter.x;

    /// <summary>World Y of the trigger's top.</summary>
    public float Top => WorldCenter.y + HalfHeight;

    /// <summary>World Y of the trigger's bottom.</summary>
    public float Bottom => WorldCenter.y - HalfHeight;

    private Vector3 WorldCenter => transform.TransformPoint(Box.center);
    private float HalfHeight => Mathf.Abs(Box.size.y * transform.lossyScale.y) * 0.5f;


    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        active.Clear();
        EnabledEvent = null;
        DisabledEvent = null;
        ChangedEvent = null;
    }

    protected virtual void Awake()
    {
        Box.isTrigger = true;
    }

    protected virtual void OnEnable()
    {
        active.Add(this);
        EnabledEvent?.Invoke(this);
    }

    protected virtual void OnDisable()
    {
        active.Remove(this);
        DisabledEvent?.Invoke(this);
    }

    /// <summary>Raises ChangedEvent while enabled. Called after the trigger's size or position changes.</summary>
    protected void NotifyChanged()
    {
        if (isActiveAndEnabled)
            ChangedEvent?.Invoke(this);
    }
}
