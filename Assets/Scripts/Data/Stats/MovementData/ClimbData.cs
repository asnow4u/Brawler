using UnityEngine;

[CreateAssetMenu(fileName = "Climb", menuName = "ScriptableObjects/SceneObject/Movement/Climb")]
public class ClimbData : BaseMovementData
{
    [Tooltip("Vertical speed while climbing up or down a rope.")]
    public float ClimbSpeed;

    [Tooltip("Upward velocity of the hop when jumping off a rope.")]
    public float JumpOffVelocity;

    public override bool IsValid()
    {
        return AnimationData.Animation != null &&
               ClimbSpeed > 0 &&
               JumpOffVelocity >= 0;
    }
}
