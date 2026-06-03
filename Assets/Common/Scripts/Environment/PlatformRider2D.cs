using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class PlatformRider2D : MonoBehaviour
{
    [SerializeField, Min(0.01f)] private float supportCheckDistance = 0.16f;
    [SerializeField, Range(0.01f, 1f)] private float minSupportNormalY = 0.2f;

    private readonly RaycastHit2D[] supportHits = new RaycastHit2D[8];

    private Collider2D bodyCollider;
    private CloudPlatform currentPlatform;

    public CloudPlatform CurrentPlatform => currentPlatform;
    public bool IsRidingPlatform => currentPlatform != null && currentPlatform.IsActiveInTimeline;
    public Vector2 CurrentPlatformVelocity => IsRidingPlatform ? currentPlatform.CurrentVelocity : Vector2.zero;

    private void Awake()
    {
        bodyCollider = GetComponent<Collider2D>();
    }

    private void FixedUpdate()
    {
        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsTimeControlActive)
        {
            currentPlatform = null;
            return;
        }

        UpdateCurrentPlatform();
    }

    private void UpdateCurrentPlatform()
    {
        if (bodyCollider == null)
        {
            currentPlatform = null;
            return;
        }

        var filter = new ContactFilter2D
        {
            useTriggers = false
        };

        var hitCount = bodyCollider.Cast(Vector2.down, filter, supportHits, supportCheckDistance);
        CloudPlatform bestPlatform = null;
        var bestDistance = float.PositiveInfinity;

        for (var i = 0; i < hitCount; i++)
        {
            var hit = supportHits[i];
            var hitCollider = hit.collider;
            if (hitCollider == null || hit.normal.y < minSupportNormalY)
            {
                continue;
            }

            var platform = hitCollider.GetComponentInParent<CloudPlatform>();
            if (platform == null || !platform.IsActiveInTimeline)
            {
                continue;
            }

            if (hit.distance < bestDistance)
            {
                bestDistance = hit.distance;
                bestPlatform = platform;
            }
        }

        currentPlatform = bestPlatform;
    }
}
