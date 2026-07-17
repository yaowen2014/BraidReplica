using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CannonFacingController : MonoBehaviour
{
    public enum FacingDirection
    {
        Right = 0,
        Left = 1
    }

    private const string BasePath = "Base";
    private const string BarrelPath = "Barrel";

    [SerializeField] private FacingDirection facingDirection = FacingDirection.Right;
    [SerializeField, HideInInspector] private FacingDirection lastAppliedFacingDirection = FacingDirection.Right;
    [SerializeField, HideInInspector] private bool hasAppliedFacingDirection;

    public FacingDirection Facing => facingDirection;

    private void Awake()
    {
        ApplyFacing(false);
    }

    private void OnEnable()
    {
        ApplyFacing(false);
    }

    private void OnValidate()
    {
        var shouldApplyDefaultBarrelRotation =
            hasAppliedFacingDirection && facingDirection != lastAppliedFacingDirection;
        ApplyFacing(shouldApplyDefaultBarrelRotation);
    }

    public void SetFacingDirection(FacingDirection direction)
    {
        var shouldApplyDefaultBarrelRotation = facingDirection != direction;
        facingDirection = direction;
        ApplyFacing(shouldApplyDefaultBarrelRotation);
    }

    private void ApplyFacing(bool shouldApplyDefaultBarrelRotation)
    {
        ApplyLocalMirror(transform.Find(BasePath));
        ApplyBarrelFacing(transform.Find(BarrelPath), shouldApplyDefaultBarrelRotation);
        lastAppliedFacingDirection = facingDirection;
        hasAppliedFacingDirection = true;
    }

    private void ApplyLocalMirror(Transform target)
    {
        if (target == null)
        {
            return;
        }

        var localScale = target.localScale;
        var targetSign = facingDirection == FacingDirection.Left ? -1f : 1f;
        localScale.x = Mathf.Abs(localScale.x) * targetSign;
        target.localScale = localScale;
    }

    private void ApplyBarrelFacing(Transform barrel, bool shouldApplyDefaultBarrelRotation)
    {
        if (barrel == null)
        {
            return;
        }

        var barrelScale = barrel.localScale;
        barrelScale.x = Mathf.Abs(barrelScale.x);
        barrel.localScale = barrelScale;

        if (shouldApplyDefaultBarrelRotation)
        {
            barrel.localRotation = facingDirection == FacingDirection.Left
                ? Quaternion.Euler(0f, 0f, 180f)
                : Quaternion.identity;
        }

        var spriteRenderer = barrel.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            spriteRenderer.flipY = facingDirection == FacingDirection.Left;
        }
    }
}
