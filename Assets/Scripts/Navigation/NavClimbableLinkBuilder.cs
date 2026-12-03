using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds Climbable links for one climbable: every way onto it paired with every way off it, added to the
/// table owned by the climbable so they can be removed together.
///   Entries - grabbing it from the ground below, jumping onto it from the ground below or from a ledge
///             facing it, and grabbing its top from a surface beside it.
///   Exits   - climbing down onto the ground below, hopping off from a sampled height onto a landing, and
///             ledge climbing onto a surface beside its top.
/// Requirements that depend on the agent are checked by LevelNavigator during search.
/// </summary>
public static class NavClimbableLinkBuilder
{
    public struct Settings
    {
        /// <summary>Horizontal reach of jumps onto it and hops off it, in world units.</summary>
        public float MaxReach;
        /// <summary>Largest rise of a jump onto it or a hop off it, in world units.</summary>
        public float MaxRise;
        /// <summary>Largest drop below it to a landing, in world units.</summary>
        public float MaxDrop;
        /// <summary>Spacing between sampled heights and landing columns, in world units.</summary>
        public float SampleInterval;
        /// <summary>Horizontal distance from it searched for a surface beside its top, in world units.</summary>
        public float TopReach;
        /// <summary>Cost multiplier for the distance climbed.</summary>
        public float CostMultiplier;
    }

    private struct EntryCandidate
    {
        public int Node;
        public NavClimbEntry Kind;
        public float SurfaceY;
        public float Dx;
    }

    private struct ExitCandidate
    {
        public int Node;
        public NavClimbExit Kind;
        public float SurfaceY;
        public float FeetY;
        public float Dx;
    }

    // Height above its bottom from which ground below it is looked for, in world units.
    private const float BelowProbeLift = 0.5f;
    // Heights below and above its top searched for a surface beside it, in world units.
    private const float TopSurfaceBelow = 1f;
    private const float TopSurfaceAbove = 1f;
    // Most ledges per side that jump entries are made from.
    private const int MaxJumpEntriesPerSide = 2;
    // Smallest horizontal distance of a hop landing from it, in world units.
    private const float MinHopDistance = 0.75f;
    // Height above the hop feet height the hop's line of flight is checked from, in world units.
    private const float HopLineLift = 0.5f;


    /// <summary>Adds the climbable's links to the table. Returns how many were added.</summary>
    public static int Build(NavGrid grid, NavLinkTable table, Climbable climbable, Settings settings)
    {
        float x = climbable.X;
        float top = climbable.Top;
        float bottom = climbable.Bottom;

        if (top - bottom < grid.Spacing)
            return 0;

        List<EntryCandidate> entries = new List<EntryCandidate>();
        List<ExitCandidate> exits = new List<ExitCandidate>();

        CollectEntries(grid, x, top, bottom, settings, entries);
        CollectExits(grid, x, top, bottom, settings, exits);

        int built = 0;

        foreach (EntryCandidate entry in entries)
        {
            foreach (ExitCandidate exit in exits)
            {
                if (entry.Node == exit.Node)
                    continue;

                NavClimbRoute route = new NavClimbRoute
                {
                    X = x,
                    Top = top,
                    Bottom = bottom,
                    Entry = entry.Kind,
                    EntrySurfaceY = entry.SurfaceY,
                    EntryDx = entry.Dx,
                    Exit = exit.Kind,
                    ExitFeetY = exit.FeetY,
                    ExitSurfaceY = exit.SurfaceY,
                    ExitDx = exit.Dx,
                };

                NavLink link = new NavLink
                {
                    Type = NavLinkType.Climbable,
                    FromNode = entry.Node,
                    ToNode = exit.Node,
                    Route = route,
                    Cost = RouteCost(grid, entry, exit, x, bottom, settings),
                };

                table.AddOwned(link, climbable);
                built++;
            }
        }

        return built;
    }


    #region Entries

    private static void CollectEntries(NavGrid grid, float x, float top, float bottom, Settings settings, List<EntryCandidate> entries)
    {
        if (TryGetGroundBelow(grid, x, bottom, settings.MaxRise, out int below))
        {
            float surfaceY = grid.SurfaceY(below);

            entries.Add(new EntryCandidate { Node = below, Kind = NavClimbEntry.Bottom, SurfaceY = surfaceY });
            entries.Add(new EntryCandidate { Node = below, Kind = NavClimbEntry.Jump, SurfaceY = surfaceY });
        }

        for (int side = -1; side <= 1; side += 2)
        {
            CollectJumpEntries(grid, x, top, bottom, side, settings, entries);

            if (TryFindSideGround(grid, x, side, top + TopSurfaceAbove, top - TopSurfaceBelow, settings.TopReach, out int beside))
                entries.Add(new EntryCandidate { Node = beside, Kind = NavClimbEntry.Top, SurfaceY = grid.SurfaceY(beside) });
        }
    }

    /// <summary>Ledges on one side facing the climbable, nearest first, that can be jumped from onto it.</summary>
    private static void CollectJumpEntries(NavGrid grid, float x, float top, float bottom, int side, Settings settings, List<EntryCandidate> entries)
    {
        if (!grid.TryGetCoordinates(new Vector3(x, bottom, 0f), out int climbableColumn, out _))
            return;

        NavNodeFlags facingEdge = side > 0 ? NavNodeFlags.LeftEdge : NavNodeFlags.RightEdge;

        int maxColumns = Mathf.CeilToInt(settings.MaxReach / grid.Spacing);
        int topRow = RowOf(grid, top);
        int bottomRow = RowOf(grid, bottom - settings.MaxRise);
        int found = 0;

        for (int offset = 1; offset <= maxColumns && found < MaxJumpEntriesPerSide; offset++)
        {
            int column = climbableColumn + side * offset;

            if (column < 0 || column >= grid.Columns)
                break;

            if (!TryFindTopGround(grid, column, topRow, bottomRow, out int node))
                continue;

            if (!grid.Get(node).Has(facingEdge))
                continue;

            entries.Add(new EntryCandidate
            {
                Node = node,
                Kind = NavClimbEntry.Jump,
                SurfaceY = grid.SurfaceY(node),
                Dx = x - grid.NodePosition(node).x,
            });

            found++;
        }
    }

    #endregion


    #region Exits

    private static void CollectExits(NavGrid grid, float x, float top, float bottom, Settings settings, List<ExitCandidate> exits)
    {
        if (TryGetGroundBelow(grid, x, bottom, settings.MaxDrop, out int below))
            exits.Add(new ExitCandidate { Node = below, Kind = NavClimbExit.Bottom, SurfaceY = grid.SurfaceY(below) });

        for (int side = -1; side <= 1; side += 2)
        {
            if (!TryFindSideGround(grid, x, side, top + TopSurfaceAbove, top - TopSurfaceBelow, settings.TopReach, out int beside))
                continue;

            exits.Add(new ExitCandidate
            {
                Node = beside,
                Kind = NavClimbExit.Top,
                SurfaceY = grid.SurfaceY(beside),
                Dx = grid.NodePosition(beside).x - x,
            });
        }

        CollectHopExits(grid, x, top, bottom, settings, exits);
    }

    /// <summary>
    /// Landings reachable by hopping off from sampled feet heights along the climbable. Each landing keeps the
    /// lowest height it can be dropped down to, or the highest height when it is only reached by hopping up.
    /// </summary>
    private static void CollectHopExits(NavGrid grid, float x, float top, float bottom, Settings settings, List<ExitCandidate> exits)
    {
        if (!grid.TryGetCoordinates(new Vector3(x, bottom, 0f), out int climbableColumn, out _))
            return;

        Dictionary<int, ExitCandidate> best = new Dictionary<int, ExitCandidate>();

        float interval = Mathf.Max(grid.Spacing, settings.SampleInterval);
        int columnStep = Mathf.Max(1, Mathf.RoundToInt(interval / grid.Spacing));
        int minColumns = Mathf.Max(1, Mathf.CeilToInt(MinHopDistance / grid.Spacing));
        int maxColumns = Mathf.CeilToInt(settings.MaxReach / grid.Spacing);

        for (float feetY = bottom; feetY <= top; feetY += interval)
        {
            int topRow = RowOf(grid, feetY + settings.MaxRise);
            int bottomRow = RowOf(grid, feetY - settings.MaxDrop);

            for (int side = -1; side <= 1; side += 2)
            {
                for (int offset = minColumns; offset <= maxColumns; offset += columnStep)
                {
                    int column = climbableColumn + side * offset;

                    if (column < 0 || column >= grid.Columns)
                        break;

                    if (!TryFindTopGround(grid, column, topRow, bottomRow, out int landing))
                        continue;

                    float surfaceY = grid.SurfaceY(landing);

                    // A landing already reached by dropping down keeps its lower height.
                    if (best.TryGetValue(landing, out ExitCandidate previous) && previous.SurfaceY <= previous.FeetY)
                        continue;

                    if (!IsLineOpen(grid, new Vector3(x, feetY + HopLineLift, 0f), grid.NodePosition(landing)))
                        continue;

                    best[landing] = new ExitCandidate
                    {
                        Node = landing,
                        Kind = NavClimbExit.Hop,
                        SurfaceY = surfaceY,
                        FeetY = feetY,
                        Dx = grid.NodePosition(landing).x - x,
                    };
                }
            }
        }

        exits.AddRange(best.Values);
    }

    #endregion


    #region Helpers

    /// <summary>Distance moved to the climbable, distance climbed scaled by the cost multiplier, and distance from where it gets off to the landing.</summary>
    private static float RouteCost(NavGrid grid, EntryCandidate entry, ExitCandidate exit, float x, float bottom, Settings settings)
    {
        float entryFeetY = entry.Kind == NavClimbEntry.Top ? entry.SurfaceY - 1f : Mathf.Max(entry.SurfaceY, bottom - 1f);

        float exitFeetY;

        switch (exit.Kind)
        {
            case NavClimbExit.Hop:
                exitFeetY = exit.FeetY;
                break;

            case NavClimbExit.Top:
                exitFeetY = exit.SurfaceY - 1f;
                break;

            default:
                exitFeetY = Mathf.Max(exit.SurfaceY, bottom - 1f);
                break;
        }

        Vector3 landing = grid.NodePosition(exit.Node);
        float exitDistance = Vector2.Distance(new Vector2(x, exitFeetY), new Vector2(landing.x, landing.y));

        return Mathf.Abs(entry.Dx) + Mathf.Abs(exitFeetY - entryFeetY) * settings.CostMultiplier + exitDistance;
    }

    /// <summary>The first ground cell below a little above the climbable's bottom, within the given drop.</summary>
    private static bool TryGetGroundBelow(NavGrid grid, float x, float bottom, float maxDrop, out int node)
    {
        return grid.TryGetGroundBelow(new Vector3(x, bottom + BelowProbeLift, 0f), maxDrop + BelowProbeLift, out node);
    }

    /// <summary>The topmost ground between two heights in the nearest column beside the climbable that has any, within reach.</summary>
    private static bool TryFindSideGround(NavGrid grid, float x, int side, float topY, float bottomY, float reach, out int node)
    {
        node = -1;

        if (!grid.TryGetCoordinates(new Vector3(x, bottomY, 0f), out int climbableColumn, out _))
            return false;

        int maxColumns = Mathf.Max(1, Mathf.CeilToInt(reach / grid.Spacing));
        int topRow = RowOf(grid, topY);
        int bottomRow = RowOf(grid, bottomY);

        for (int offset = 1; offset <= maxColumns; offset++)
        {
            int column = climbableColumn + side * offset;

            if (column < 0 || column >= grid.Columns)
                return false;

            if (TryFindTopGround(grid, column, topRow, bottomRow, out node))
                return true;
        }

        return false;
    }

    /// <summary>First ground cell scanning down a column between two rows, inclusive.</summary>
    private static bool TryFindTopGround(NavGrid grid, int column, int topRow, int bottomRow, out int node)
    {
        for (int row = topRow; row >= bottomRow; row--)
        {
            if (!grid.IsGroundInBounds(column, row))
                continue;

            node = grid.Index(column, row);
            return true;
        }

        node = -1;
        return false;
    }

    /// <summary>Whether every cell along a straight line is open.</summary>
    private static bool IsLineOpen(NavGrid grid, Vector3 from, Vector3 to)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / grid.Spacing));

        for (int i = 0; i <= steps; i++)
        {
            Vector3 point = Vector3.Lerp(from, to, i / (float)steps);

            if (!grid.TryGetCoordinates(point, out int column, out int row))
                return false;

            if (grid.Get(column, row).IsBlocked)
                return false;
        }

        return true;
    }

    private static int RowOf(NavGrid grid, float y)
    {
        return Mathf.Clamp(Mathf.FloorToInt((y - grid.Origin.y) / grid.Spacing), 0, grid.Rows - 1);
    }

    #endregion
}
