using UnityEngine;

/// <summary>
/// Time-control bridge for a visual Animator nested below a logical rewind
/// entity. Nested visual objects are reconstructed together with their owner,
/// so recording an independent entity and Animator channel for them would
/// leave an unmaterializable history entry when that owner is destroyed.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class RewindNestedAnimatorPlaybackController : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private RewindEntity ownerEntity;

    private float normalPlaybackSpeed = 1f;
    private bool capturedNormalPlaybackSpeed;

    private void Awake()
    {
        EnsureAnimator();
        CaptureNormalPlaybackSpeed();
    }

    private void Update()
    {
        ApplyTimeControl();
    }

    public void SetOwner(RewindEntity owner)
    {
        ownerEntity = owner;
        EnsureAnimator();
        CaptureNormalPlaybackSpeed();
        ApplyTimeControl();
    }

    private void ApplyTimeControl()
    {
        EnsureAnimator();
        if (animator == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        animator.speed = manager != null && ownerEntity != null &&
            !manager.ShouldAdvanceWorldSimulation(ownerEntity)
            ? 0f
            : normalPlaybackSpeed;
    }

    private void EnsureAnimator()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }
    }

    private void CaptureNormalPlaybackSpeed()
    {
        if (!capturedNormalPlaybackSpeed && animator != null)
        {
            normalPlaybackSpeed = animator.speed;
            capturedNormalPlaybackSpeed = true;
        }
    }
}
