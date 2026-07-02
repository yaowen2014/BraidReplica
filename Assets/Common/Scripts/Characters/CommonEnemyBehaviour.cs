using UnityEngine;

public abstract class CommonEnemyBehaviour : MonoBehaviour
{
    public abstract bool IsDead { get; }

    public virtual bool SupportsPlayerStomp => !IsDead;

    public abstract bool MatchesInteractionCollider(Collider2D collider);

    public abstract void Die();
}
