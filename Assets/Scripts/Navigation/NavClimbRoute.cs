using UnityEngine;

/// <summary>How an agent gets onto a climbable.</summary>
public enum NavClimbEntry
{
    /// <summary>Grabs it from the ground below.</summary>
    Bottom,

    /// <summary>Jumps onto it and grabs it in the air.</summary>
    Jump,

    /// <summary>Grabs its top from a surface beside it by holding down.</summary>
    Top,
}


/// <summary>How an agent gets off a climbable.</summary>
public enum NavClimbExit
{
    /// <summary>Climbs down past its bottom onto the ground below.</summary>
    Bottom,

    /// <summary>Hops off from a height onto a landing.</summary>
    Hop,

    /// <summary>Ledge climbs onto a surface beside it.</summary>
    Top,

    /// <summary>Climbs to a height and stays on it. Only ends paths built by TryFindPathToClimbable.</summary>
    Hold,
}


/// <summary>
/// A route onto a climbable, along it, and off it, carried by a Climbable link. Heights are world Y.
/// Requirements that depend on the agent's height are worked out from it when searching and following.
/// </summary>
public class NavClimbRoute
{
    /// <summary>Distance an agent must overlap the climbable to grab it, in world units.</summary>
    public const float GrabMargin = 0.1f;

    /// <summary>Height above its top a surface may be for a Top exit, as a fraction of the agent's height.</summary>
    public const float TopExitAboveFraction = 0.15f;

    /// <summary>Height of the agent's center above the surface when mounting it on a Top exit, as a fraction of its height.</summary>
    public const float TopExitCenterFraction = 0.1f;

    public float X;
    public float Top;
    public float Bottom;

    public NavClimbEntry Entry;

    /// <summary>Surface the agent starts from.</summary>
    public float EntrySurfaceY;

    /// <summary>Horizontal distance from the start to the climbable, signed. Jump entries.</summary>
    public float EntryDx;

    public NavClimbExit Exit;

    /// <summary>Feet height the agent hops from, or holds at. Hop and Hold exits.</summary>
    public float ExitFeetY;

    /// <summary>Surface the agent ends on.</summary>
    public float ExitSurfaceY;

    /// <summary>Horizontal distance from the climbable to the landing, signed. Hop and Top exits.</summary>
    public float ExitDx;

    public float ExitDirection => ExitDx >= 0f ? 1f : -1f;


    /// <summary>
    /// Feet height at which a jumping agent grabs: level with its launch where the climbable spans it,
    /// otherwise just high enough to reach the bottom, never so high its center passes the top.
    /// </summary>
    public float JumpGrabFeetY(float height)
    {
        return Mathf.Clamp(EntrySurfaceY, Bottom - height + GrabMargin, Top - height * 0.5f);
    }

    /// <summary>Center height to climb to before hopping off, or to hold at.</summary>
    public float HopExitCenterY(float height)
    {
        return ExitFeetY + height * 0.5f;
    }

    /// <summary>Center height to climb to before mounting the surface beside the top. Never above the top.</summary>
    public float TopExitCenterY(float height)
    {
        return Mathf.Min(Top, ExitSurfaceY + height * TopExitCenterFraction);
    }
}
