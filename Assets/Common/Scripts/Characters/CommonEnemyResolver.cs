using UnityEngine;

public static class CommonEnemyResolver
{
    public static bool TryResolve(Collider2D other, out CommonEnemyBehaviour enemy)
    {
        enemy = null;
        if (other == null)
        {
            return false;
        }

        enemy = other.GetComponent<CommonEnemyBehaviour>();
        if (enemy != null && enemy.MatchesInteractionCollider(other))
        {
            return true;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            enemy = attachedBody.GetComponent<CommonEnemyBehaviour>();
            if (enemy != null && enemy.MatchesInteractionCollider(other))
            {
                return true;
            }
        }

        enemy = other.GetComponentInParent<CommonEnemyBehaviour>();
        return enemy != null && enemy.MatchesInteractionCollider(other);
    }
}
