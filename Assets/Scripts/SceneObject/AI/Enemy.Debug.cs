using UnityEngine;

/// <summary>
/// Debug for the enemy: awareness gizmos drawn while selected. The Debug fields are drawn last in the
/// inspector.
/// </summary>
internal abstract partial class Enemy
{
    private static readonly Color EngageColor = Color.yellow;
    private static readonly Color DisengageColor = new Color(1f, 0.5f, 0f);
    private static readonly Color SearchColor = new Color(1f, 0.6f, 0f);
    private static readonly Color AlertedColor = Color.magenta;
    private static readonly Color FleeColor = Color.cyan;
    private static readonly Color BroadcastColor = new Color(1f, 0f, 1f, 0.35f);

    [Header("Debug")]
    [DebugField]
    [SerializeField] private bool drawAwareness = false;


    private void OnDrawGizmosSelected()
    {
        if (!drawAwareness || behaviorData == null)
            return;

        DrawAwarenessRadii();
        DrawPlayerLink();
        DrawArchetypeGizmos();
    }

    /// <summary>Gizmos specific to a subclass, drawn when awareness gizmos are on.</summary>
    protected virtual void DrawArchetypeGizmos() { }

    private void DrawAwarenessRadii()
    {
        Gizmos.color = EngageColor;
        Gizmos.DrawWireSphere(transform.position, behaviorData.EngageRadius);

        Gizmos.color = BroadcastColor;
        Gizmos.DrawWireSphere(transform.position, behaviorData.BroadcastRadius);

        IEnemyIdleBehavior gizmoIdleBehavior = idleBehavior ?? CreateIdleBehavior();

        if (gizmoIdleBehavior != null)
        {
            gizmoIdleBehavior.DrawHomeGizmos(behaviorData.DisengageRadius);
            return;
        }

        Gizmos.color = DisengageColor;
        Gizmos.DrawWireSphere(transform.position, behaviorData.DisengageRadius);
    }

    private void DrawPlayerLink()
    {
        if (!Application.isPlaying || player == null)
            return;

        Gizmos.color = state == EnemyState.Engaged ? Color.red
                     : state == EnemyState.Alerted ? AlertedColor
                     : state == EnemyState.Searching ? SearchColor
                     : state == EnemyState.Fleeing ? FleeColor
                     : Color.grey;
        Gizmos.DrawLine(Bounds.center, player.Bounds.center);

        if (state != EnemyState.Searching)
            return;

        Gizmos.color = SearchColor;
        Gizmos.DrawWireSphere(lastKnownPlayerPosition, 0.4f);
    }
}
