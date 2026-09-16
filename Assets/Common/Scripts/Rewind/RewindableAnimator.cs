using UnityEngine;

/// <summary>
/// Compatibility component retained for authored prefabs. A root Animator owns
/// a framework state channel, while an Animator below an existing rewind entity
/// is a derived visual and follows its parent's time-control policy instead of
/// acquiring a second rewind identity.
/// </summary>
[RequireComponent(typeof(Animator))]
public sealed class RewindableAnimator : MonoBehaviour
{
    private void Start()
    {
        EnsureRewindParticipation();
    }

    private void EnsureRewindParticipation()
    {
        // Start runs after every Awake in this prefab hierarchy. That matters
        // for factory-created roots, whose RewindEntity is configured in Awake.
        var ownerEntity = GetComponentInParent<RewindEntity>();
        if (ownerEntity != null && ownerEntity.gameObject != gameObject)
        {
            var playbackController = GetComponent<RewindNestedAnimatorPlaybackController>();
            if (playbackController == null)
            {
                playbackController = gameObject.AddComponent<RewindNestedAnimatorPlaybackController>();
            }

            playbackController.SetOwner(ownerEntity);
            return;
        }

        RewindFrameworkChannelBootstrap.EnsureAnimatorChannel(gameObject);
    }
}
