using UnityEngine;

/// <summary>
/// Attacks for the enemy: reads the attack handler's state and picks attack directions.
/// </summary>
internal abstract partial class Enemy
{
    // Optional Components
    private IAttack attack;

    protected bool IsAttacking => attack != null && attack.CurAttackState != AttackState.Null;


    private void InitializeAttack()
    {
        attack = GetComponent<IAttack>();
    }

    /// <summary>Up, down or forward toward a target, from its position relative to the enemy.</summary>
    protected Vector2 AttackDirectionTo(Vector3 targetCenter, float verticalThreshold)
    {
        float verticalOffset = targetCenter.y - Bounds.center.y;

        if (verticalOffset > verticalThreshold)
            return Vector2.up;

        if (verticalOffset < -verticalThreshold)
            return Vector2.down;

        return targetCenter.x >= Bounds.center.x ? Vector2.right : Vector2.left;
    }
}
