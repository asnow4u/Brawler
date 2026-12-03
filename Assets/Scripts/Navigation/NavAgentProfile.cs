/// <summary>Traversal capabilities and limits of one agent, used to filter the graph during search.</summary>
public struct NavAgentProfile
{
    /// <summary>Collider height in world units.</summary>
    public float Height;

    /// <summary>Has grounded movement.</summary>
    public bool CanWalk;

    /// <summary>Has ledge climbing.</summary>
    public bool CanLedgeClimb;

    /// <summary>Has a grounded jump.</summary>
    public bool HasGroundJump;

    /// <summary>Can climb climbables.</summary>
    public bool CanUseClimbable;

    /// <summary>Upward velocity of the hop off a climbable.</summary>
    public float ClimbJumpOffVelocity;

    /// <summary>Airborne physics. Filled whether or not the agent can jump.</summary>
    public AirborneEnvelope Airborne;


    public bool CanJump => HasGroundJump && Airborne.Valid;
    public bool CanFall => CanWalk && Airborne.Valid;

    /// <summary>Tallest ledge this agent can climb: 70% of its height.</summary>
    public float LedgeClimbLimit => Height * (1f - RequiredLedgeClimbPercentage);

    // Must match InputMovementHandler.requiredLedgeClimbPercentage.
    public const float RequiredLedgeClimbPercentage = 0.3f;

    /// <summary>Airborne physics of a hop off a climbable: launches at the climb jump off velocity and full aerial speed.</summary>
    public AirborneEnvelope HopEnvelope
    {
        get
        {
            AirborneEnvelope hop = Airborne;
            hop.Valid = Airborne.Valid && CanUseClimbable;
            hop.LaunchVelocity = ClimbJumpOffVelocity;
            hop.LaunchXVelocity = Airborne.MaxAerialXVelocity;
            return hop;
        }
    }


    /// <summary>A walker and ledge climber of the given height, with no airborne physics.</summary>
    public static NavAgentProfile FromHeight(float height) => new NavAgentProfile
    {
        Height = height,
        CanWalk = true,
        CanLedgeClimb = true,
    };
}
