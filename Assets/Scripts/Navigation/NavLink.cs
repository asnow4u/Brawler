using System.Collections.Generic;
using UnityEngine;

/// <summary>Traversal types between ground cells. Walk links are derived during search and never stored.</summary>
public enum NavLinkType
{
    /// <summary>Horizontally adjacent ground cells on the same row.</summary>
    Walk,

    /// <summary>Authored ledge climb.</summary>
    LedgeClimb,

    /// <summary>Grounded jump from one surface to another.</summary>
    Jump,

    /// <summary>Walking off a ledge onto a lower surface.</summary>
    Fall,

    /// <summary>Getting onto a climbable, climbing it, and getting off.</summary>
    Climbable,
}


public struct NavLink
{
    public NavLinkType Type;
    public int FromNode;
    public int ToNode;

    /// <summary>Rise from the source surface to the ledge top, in world units. Ledge climb links.</summary>
    public float RiseHeight;

    /// <summary>Horizontal distance from launch to landing, in world units. Jump and fall links.</summary>
    public float Dx;

    /// <summary>Surface to surface height change, positive upward. Jump and fall links.</summary>
    public float Dy;

    /// <summary>
    /// Height above the launch surface the arc must clear, in world units. Zero when nothing between
    /// the two ends is taller than both surfaces. Jump and fall links.
    /// </summary>
    public float RequiredApex;

    /// <summary>Route onto, along and off the climbable. Climbable links.</summary>
    public NavClimbRoute Route;

    /// <summary>What added the link with AddOwned. Null for links added with Add.</summary>
    public object Owner;

    public float Cost;
}


/// <summary>
/// Links keyed by source node. Links added with AddOwned can be removed together by their owner. Version
/// changes whenever the links change.
/// </summary>
public class NavLinkTable
{
    private readonly Dictionary<int, List<NavLink>> linksByNode = new Dictionary<int, List<NavLink>>();
    private readonly List<NavLink> allLinks = new List<NavLink>();
    private readonly Dictionary<object, List<NavLink>> linksByOwner = new Dictionary<object, List<NavLink>>();

    public int Count => allLinks.Count;
    public IReadOnlyList<NavLink> AllLinks => allLinks;
    public int Version { get; private set; }


    public void Add(NavLink link)
    {
        if (!linksByNode.TryGetValue(link.FromNode, out List<NavLink> links))
        {
            links = new List<NavLink>();
            linksByNode[link.FromNode] = links;
        }

        links.Add(link);
        allLinks.Add(link);
        Version++;
    }

    /// <summary>Adds a link that RemoveOwned removes along with every other link of the same owner.</summary>
    public void AddOwned(NavLink link, object owner)
    {
        link.Owner = owner;
        Add(link);

        if (!linksByOwner.TryGetValue(owner, out List<NavLink> owned))
        {
            owned = new List<NavLink>();
            linksByOwner[owner] = owned;
        }

        owned.Add(link);
    }

    /// <summary>Removes every link added by the owner.</summary>
    public void RemoveOwned(object owner)
    {
        if (owner == null || !linksByOwner.Remove(owner, out List<NavLink> owned))
            return;

        HashSet<int> fromNodes = new HashSet<int>();

        for (int i = 0; i < owned.Count; i++)
            fromNodes.Add(owned[i].FromNode);

        foreach (int fromNode in fromNodes)
        {
            if (linksByNode.TryGetValue(fromNode, out List<NavLink> links))
                links.RemoveAll(link => link.Owner == owner);
        }

        allLinks.RemoveAll(link => link.Owner == owner);
        Version++;
    }

    public bool TryGetLinks(int fromNode, out List<NavLink> links)
    {
        return linksByNode.TryGetValue(fromNode, out links);
    }

    /// <summary>The links added by the owner with AddOwned.</summary>
    public bool TryGetOwned(object owner, out List<NavLink> links)
    {
        links = null;
        return owner != null && linksByOwner.TryGetValue(owner, out links);
    }

    public void Clear()
    {
        linksByNode.Clear();
        allLinks.Clear();
        linksByOwner.Clear();
        Version++;
    }

    public int CountOfType(NavLinkType type)
    {
        int count = 0;

        for (int i = 0; i < allLinks.Count; i++)
        {
            if (allLinks[i].Type == type)
                count++;
        }

        return count;
    }
}


/// <summary>Gizmo color for each traversal type.</summary>
public static class NavLinkColors
{
    public static Color For(NavLinkType type)
    {
        switch (type)
        {
            case NavLinkType.LedgeClimb: return Color.magenta;
            case NavLinkType.Jump: return new Color(1f, 0.55f, 0f);
            case NavLinkType.Fall: return new Color(0.35f, 0.7f, 1f);
            case NavLinkType.Climbable: return new Color(0.4f, 1f, 0.4f);
            default: return Color.yellow;
        }
    }
}
