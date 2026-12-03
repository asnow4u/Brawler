using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A* over ground cells. Walk neighbors come from same-row adjacency; all other links come from the
/// link table, filtered by the agent's profile. Search state is stamped per query rather than cleared.
/// A search can have several goals and ends at the nearest one reached.
/// </summary>
public class LevelNavigator
{
    /// <summary>Clearance required above a link's RequiredApex for a jump over it.</summary>
    public const float JumpApexMargin = 0.35f;

    /// <summary>How far straight down to look for ground under a position, in world units.</summary>
    public float SnapDrop = 3f;

    /// <summary>How far in any direction to look for ground when nothing is directly below, in world units.</summary>
    public float SnapRadius = 4f;

    private readonly NavGrid grid;
    private readonly NavLinkTable links;

    private readonly float[] gScore;
    private readonly int[] cameFrom;
    private readonly NavLinkType[] cameFromType;
    private readonly NavClimbRoute[] cameFromRoute;
    private readonly int[] openStamp;
    private readonly int[] closedStamp;
    private readonly int[] goalStamp;
    private int currentStamp;

    private readonly List<Vector3> heuristicTargets = new List<Vector3>();
    private readonly Dictionary<int, NavClimbRoute> entryRoutes = new Dictionary<int, NavClimbRoute>();

    private readonly MinHeap open = new MinHeap(256);


    public LevelNavigator(NavGrid grid, NavLinkTable links)
    {
        this.grid = grid;
        this.links = links;

        int count = grid.NodeCount;

        gScore = new float[count];
        cameFrom = new int[count];
        cameFromType = new NavLinkType[count];
        cameFromRoute = new NavClimbRoute[count];
        openStamp = new int[count];
        closedStamp = new int[count];
        goalStamp = new int[count];
    }


    #region Search

    /// <summary>
    /// Fills path with a route from start to destination. False when either end cannot be resolved,
    /// both resolve to the same cell, or no route exists for this agent.
    /// </summary>
    public bool TryFindPath(Vector3 start, Vector3 destination, NavAgentProfile profile, NavPath path)
    {
        path.Clear();

        if (!TryResolveNode(start, out int startNode) || !TryResolveNode(destination, out int goalNode))
            return false;

        if (startNode == goalNode)
            return false;

        BeginSearch();
        MarkGoal(goalNode);

        int reached = Search(startNode, profile);

        if (reached < 0)
            return false;

        BuildPath(startNode, reached, path);
        return true;
    }

    /// <summary>
    /// Whether a route exists from start to destination for this agent. True when both resolve to the
    /// same cell. Uses the given path as scratch space.
    /// </summary>
    public bool IsReachable(Vector3 start, Vector3 destination, NavAgentProfile profile, NavPath scratch)
    {
        if (!TryResolveNode(start, out int startNode) || !TryResolveNode(destination, out int goalNode))
            return false;

        if (startNode == goalNode)
            return true;

        return TryFindPath(start, destination, profile, scratch);
    }

    /// <summary>
    /// Fills path with a route from start to the nearest way onto the climbable whose links were added by the
    /// owner, ending with a Climbable segment that gets onto it, climbs to the center height and holds there.
    /// False when the agent cannot hold at that height, or no way onto it can be reached.
    /// </summary>
    public bool TryFindPathToClimbable(Vector3 start, object owner, float centerY, NavAgentProfile profile, NavPath path)
    {
        path.Clear();

        if (!profile.CanUseClimbable || !links.TryGetOwned(owner, out List<NavLink> owned) || owned.Count == 0)
            return false;

        if (!CanHoldOnClimbable(owned[0].Route, centerY, profile))
            return false;

        if (!TryResolveNode(start, out int startNode))
            return false;

        BeginSearch();
        entryRoutes.Clear();

        for (int i = 0; i < owned.Count; i++)
        {
            NavClimbRoute route = owned[i].Route;
            int entryNode = owned[i].FromNode;

            if (route == null || !CanEnterClimbable(route, profile) || !FitsAgent(entryNode, profile))
                continue;

            if (entryRoutes.TryGetValue(entryNode, out NavClimbRoute existing))
            {
                // Grabbing from below is preferred over jumping from the same spot.
                if (existing.Entry == NavClimbEntry.Bottom || route.Entry != NavClimbEntry.Bottom)
                    continue;
            }
            else
            {
                MarkGoal(entryNode);
            }

            entryRoutes[entryNode] = route;
        }

        if (entryRoutes.Count == 0)
            return false;

        int reached = Search(startNode, profile);

        if (reached < 0)
            return false;

        BuildPath(startNode, reached, path);

        NavClimbRoute entry = entryRoutes[reached];
        float holdFeetY = centerY - profile.Height * 0.5f;

        NavClimbRoute hold = new NavClimbRoute
        {
            X = entry.X,
            Top = entry.Top,
            Bottom = entry.Bottom,
            Entry = entry.Entry,
            EntrySurfaceY = entry.EntrySurfaceY,
            EntryDx = entry.EntryDx,
            Exit = NavClimbExit.Hold,
            ExitFeetY = holdFeetY,
            ExitSurfaceY = holdFeetY,
        };

        path.Segments.Add(new NavSegment
        {
            Type = NavLinkType.Climbable,
            FromNode = reached,
            ToNode = reached,
            FromPosition = grid.NodePosition(reached),
            ToPosition = new Vector3(entry.X, centerY, 0f),
            Route = hold,
        });

        return true;
    }

    /// <summary>Starts a new search: fresh stamps, an empty open set and no goals.</summary>
    private void BeginSearch()
    {
        currentStamp++;
        open.Clear();
        heuristicTargets.Clear();
    }

    /// <summary>Marks a node as a goal of the current search.</summary>
    private void MarkGoal(int node)
    {
        goalStamp[node] = currentStamp;
        heuristicTargets.Add(grid.NodePosition(node));
    }

    /// <summary>A* from the start to the nearest goal of the current search. The goal reached, or -1.</summary>
    private int Search(int startNode, NavAgentProfile profile)
    {
        gScore[startNode] = 0f;
        cameFrom[startNode] = -1;
        openStamp[startNode] = currentStamp;
        open.Push(startNode, Heuristic(startNode));

        while (open.Count > 0)
        {
            int current = open.Pop();

            if (closedStamp[current] == currentStamp)
                continue;

            closedStamp[current] = currentStamp;

            if (goalStamp[current] == currentStamp)
                return current;

            ExpandWalk(current, profile);
            ExpandLinks(current, profile);
        }

        return -1;
    }

    private void ExpandWalk(int current, NavAgentProfile profile)
    {
        if (!profile.CanWalk)
            return;

        int column = grid.ColumnOf(current);
        int row = grid.RowOf(current);

        TryRelaxWalk(current, column - 1, row, profile);
        TryRelaxWalk(current, column + 1, row, profile);
    }

    private void TryRelaxWalk(int current, int column, int row, NavAgentProfile profile)
    {
        if (!grid.IsGroundInBounds(column, row))
            return;

        Relax(current, grid.Index(column, row), NavLinkType.Walk, null, grid.Spacing, profile);
    }

    private void ExpandLinks(int current, NavAgentProfile profile)
    {
        if (!links.TryGetLinks(current, out List<NavLink> nodeLinks))
            return;

        for (int i = 0; i < nodeLinks.Count; i++)
        {
            NavLink link = nodeLinks[i];

            if (!CanTraverse(link, profile))
                continue;

            Relax(current, link.ToNode, link.Type, link.Route, link.Cost, profile);
        }
    }

    private void Relax(int current, int neighbor, NavLinkType type, NavClimbRoute route, float cost, NavAgentProfile profile)
    {
        if (closedStamp[neighbor] == currentStamp)
            return;

        if (!FitsAgent(neighbor, profile))
            return;

        float tentative = gScore[current] + cost;

        if (openStamp[neighbor] == currentStamp && tentative >= gScore[neighbor])
            return;

        gScore[neighbor] = tentative;
        cameFrom[neighbor] = current;
        cameFromType[neighbor] = type;
        cameFromRoute[neighbor] = route;
        openStamp[neighbor] = currentStamp;

        open.Push(neighbor, tentative + Heuristic(neighbor));
    }

    /// <summary>Distance to the nearest goal of the current search.</summary>
    private float Heuristic(int node)
    {
        Vector3 position = grid.NodePosition(node);
        float nearest = float.PositiveInfinity;

        for (int i = 0; i < heuristicTargets.Count; i++)
            nearest = Mathf.Min(nearest, Vector3.Distance(position, heuristicTargets[i]));

        return nearest;
    }

    #endregion


    #region Resolving Positions

    /// <summary>
    /// Resolves a position to the ground cell beneath it, probing straight down from slightly above
    /// the position. Falls back to the nearest ground in any direction.
    /// </summary>
    public bool TryResolveNode(Vector3 position, out int node)
    {
        float lift = grid.Spacing * 2f;
        Vector3 probe = position + Vector3.up * lift;

        if (grid.TryGetGroundBelow(probe, SnapDrop + lift, out node))
            return true;

        return grid.TryGetNearestGround(position, SnapRadius, out node);
    }

    #endregion


    #region Agent Constraints

    /// <summary>Whether the agent fits vertically in a cell.</summary>
    private bool FitsAgent(int node, NavAgentProfile profile)
    {
        return grid.Get(node).Clearance >= profile.Height;
    }

    private bool CanTraverse(NavLink link, NavAgentProfile profile)
    {
        switch (link.Type)
        {
            case NavLinkType.LedgeClimb:
                return profile.CanLedgeClimb && link.RiseHeight <= profile.LedgeClimbLimit;

            case NavLinkType.Climbable:
                return CanTraverseClimbable(link.Route, profile);

            case NavLinkType.Jump:
                return CanTraverseJump(link, profile);

            case NavLinkType.Fall:
                return profile.CanFall && profile.Airborne.CanFallTo(link.Dx, link.Dy);

            default:
                return true;
        }
    }

    /// <summary>Whether the agent can reach the landing and clear any obstruction between.</summary>
    private bool CanTraverseJump(NavLink link, NavAgentProfile profile)
    {
        if (!profile.CanJump)
            return false;

        if (!profile.Airborne.CanJumpTo(link.Dx, link.Dy))
            return false;

        return link.RequiredApex <= 0f || profile.Airborne.ApexHeight >= link.RequiredApex + JumpApexMargin;
    }

    /// <summary>Whether the agent can get onto the climbable, climb to where it gets off, and get off.</summary>
    private static bool CanTraverseClimbable(NavClimbRoute route, NavAgentProfile profile)
    {
        if (route == null || !profile.CanUseClimbable)
            return false;

        return CanEnterClimbable(route, profile) && CanExitClimbable(route, profile);
    }

    private static bool CanEnterClimbable(NavClimbRoute route, NavAgentProfile profile)
    {
        float height = profile.Height;

        switch (route.Entry)
        {
            case NavClimbEntry.Bottom:
                return route.Bottom < route.EntrySurfaceY + height - NavClimbRoute.GrabMargin;

            case NavClimbEntry.Jump:
                if (!profile.CanJump)
                    return false;

                float grabFeetY = route.JumpGrabFeetY(height);
                return profile.Airborne.CanJumpTo(route.EntryDx, grabFeetY - route.EntrySurfaceY);

            default:
                return route.EntrySurfaceY <= route.Top + height * 0.5f - NavClimbRoute.GrabMargin;
        }
    }

    /// <summary>Whether the agent can hold on the climbable with its center at the given height.</summary>
    private static bool CanHoldOnClimbable(NavClimbRoute route, float centerY, NavAgentProfile profile)
    {
        if (route == null)
            return false;

        float halfHeight = profile.Height * 0.5f;

        return centerY <= route.Top && centerY + halfHeight >= route.Bottom + NavClimbRoute.GrabMargin;
    }

    private static bool CanExitClimbable(NavClimbRoute route, NavAgentProfile profile)
    {
        float height = profile.Height;

        switch (route.Exit)
        {
            case NavClimbExit.Hop:
                if (route.HopExitCenterY(height) > route.Top)
                    return false;

                if (route.ExitFeetY + height < route.Bottom + NavClimbRoute.GrabMargin)
                    return false;

                return profile.HopEnvelope.CanJumpTo(route.ExitDx, route.ExitSurfaceY - route.ExitFeetY);

            case NavClimbExit.Top:
                return profile.CanLedgeClimb &&
                       route.ExitSurfaceY <= route.Top + height * NavClimbRoute.TopExitAboveFraction;

            default:
                return true;
        }
    }

    #endregion


    #region Path Construction

    /// <summary>Builds the path back from the goal, merging consecutive walk steps into one segment.</summary>
    private void BuildPath(int startNode, int goalNode, NavPath path)
    {
        int node = goalNode;

        while (node != startNode)
        {
            int previous = cameFrom[node];

            if (previous < 0)
                break;

            NavLinkType type = cameFromType[node];

            if (type == NavLinkType.Walk && TryExtendLastWalk(path, node, previous))
            {
                node = previous;
                continue;
            }

            path.Segments.Add(new NavSegment
            {
                Type = type,
                FromNode = previous,
                ToNode = node,
                FromPosition = grid.NodePosition(previous),
                ToPosition = grid.NodePosition(node),
                Route = cameFromRoute[node],
            });

            node = previous;
        }

        path.Segments.Reverse();
    }

    /// <summary>Moves the start of the last walk segment back to previous, if it begins at node.</summary>
    private bool TryExtendLastWalk(NavPath path, int node, int previous)
    {
        if (path.Count == 0)
            return false;

        int lastIndex = path.Count - 1;
        NavSegment last = path.Segments[lastIndex];

        if (last.Type != NavLinkType.Walk || last.FromNode != node)
            return false;

        last.FromNode = previous;
        last.FromPosition = grid.NodePosition(previous);
        path.Segments[lastIndex] = last;

        return true;
    }

    #endregion


    #region Min Heap

    /// <summary>Binary min heap of node indices keyed by estimated total cost.</summary>
    private class MinHeap
    {
        private int[] items;
        private float[] priorities;
        private int count;

        public int Count => count;

        public MinHeap(int capacity)
        {
            items = new int[capacity];
            priorities = new float[capacity];
        }

        public void Clear() => count = 0;

        public void Push(int item, float priority)
        {
            if (count == items.Length)
                Grow();

            items[count] = item;
            priorities[count] = priority;

            SiftUp(count);
            count++;
        }

        public int Pop()
        {
            int result = items[0];
            count--;

            items[0] = items[count];
            priorities[0] = priorities[count];

            SiftDown(0);

            return result;
        }

        private void Grow()
        {
            System.Array.Resize(ref items, items.Length * 2);
            System.Array.Resize(ref priorities, priorities.Length * 2);
        }

        private void SiftUp(int index)
        {
            while (index > 0)
            {
                int parent = (index - 1) / 2;

                if (priorities[parent] <= priorities[index])
                    break;

                Swap(parent, index);
                index = parent;
            }
        }

        private void SiftDown(int index)
        {
            while (true)
            {
                int left = index * 2 + 1;
                int right = left + 1;
                int smallest = index;

                if (left < count && priorities[left] < priorities[smallest])
                    smallest = left;

                if (right < count && priorities[right] < priorities[smallest])
                    smallest = right;

                if (smallest == index)
                    return;

                Swap(smallest, index);
                index = smallest;
            }
        }

        private void Swap(int a, int b)
        {
            (items[a], items[b]) = (items[b], items[a]);
            (priorities[a], priorities[b]) = (priorities[b], priorities[a]);
        }
    }

    #endregion
}
