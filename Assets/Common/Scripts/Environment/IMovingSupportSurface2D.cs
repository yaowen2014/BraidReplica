using UnityEngine;

public interface IMovingSupportSurface2D
{
    bool IsActiveSupportSurface { get; }
    Vector2 CurrentVelocity { get; }
}

public static class MovingSupportSurface2DResolver
{
    public static bool TryResolve(Collider2D hitCollider, out IMovingSupportSurface2D supportSurface)
    {
        supportSurface = null;
        if (hitCollider == null)
        {
            return false;
        }

        var behaviours = hitCollider.GetComponentsInParent<MonoBehaviour>(true);
        for (var i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is not IMovingSupportSurface2D candidate)
            {
                continue;
            }

            supportSurface = candidate;
            return true;
        }

        return false;
    }
}
