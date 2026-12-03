using System;

/// <summary>Marks a serialized field of a SceneObject to be drawn last in its inspector, after every other field.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class DebugFieldAttribute : Attribute { }
