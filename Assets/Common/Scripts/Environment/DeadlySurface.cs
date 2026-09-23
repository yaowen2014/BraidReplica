using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
public sealed class DeadlySurface : MonoBehaviour, IRewindToImmuneCollisionSource
{
    [SerializeField] private Collider2D killZone;
    [SerializeField] private Collider2D surfaceCollider;
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] playerHitClips;
    [SerializeField] private AudioClip[] otherCharacterHitClips;

    private void Reset()
    {
        AssignReferences();
        ApplyColliderDefaults();
    }

    private void Awake()
    {
        AssignReferences();
        ApplyColliderDefaults();
    }

    private void OnValidate()
    {
        AssignReferences();
        ApplyColliderDefaults();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryApplyHazardToTarget(other, requireImmuneTarget: false, playSourceAudio: true);
    }

    public void CollectRewindToImmuneCollisionColliders(System.Collections.Generic.List<Collider2D> destination)
    {
        AssignReferences();
        if (destination == null || killZone == null || !killZone.enabled || !killZone.gameObject.activeInHierarchy)
        {
            return;
        }

        destination.Add(killZone);
    }

    public void ApplyRewindToImmuneCollision(Collider2D immuneTarget)
    {
        // A restored hazard is only a read-only collision shape. In
        // particular, do not play its audio here: repeated restored frames
        // must not mutate or repeatedly drive the rewind source.
        TryApplyHazardToTarget(immuneTarget, requireImmuneTarget: true, playSourceAudio: false);
    }

    private void AssignReferences()
    {
        if (surfaceCollider == null)
        {
            surfaceCollider = GetComponent<Collider2D>();
        }

        if (killZone == null)
        {
            var killZoneTransform = transform.Find("KillZone");
            if (killZoneTransform != null)
            {
                killZone = killZoneTransform.GetComponent<Collider2D>();
            }
        }

        if (visualRenderer == null)
        {
            var visualTransform = transform.Find("Visual");
            if (visualTransform != null)
            {
                visualRenderer = visualTransform.GetComponent<SpriteRenderer>();
            }
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        SpatialSfxAudio.Apply(audioSource);
    }

    private void ApplyColliderDefaults()
    {
        if (surfaceCollider != null)
        {
            surfaceCollider.isTrigger = false;
        }

        if (killZone != null)
        {
            killZone.isTrigger = true;
        }

        var body = GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.bodyType = RigidbodyType2D.Kinematic;
            body.simulated = true;
            body.gravityScale = 0f;
        }
    }

    private static PlayerController FindPlayer(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player != null)
        {
            return player;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            player = attachedBody.GetComponent<PlayerController>();
            if (player != null)
            {
                return player;
            }
        }

        return other.GetComponentInParent<PlayerController>();
    }

    private static CommonEnemyBehaviour FindEnemy(Collider2D other)
    {
        return CommonEnemyResolver.TryResolve(other, out var enemy) ? enemy : null;
    }

    private static bool ShouldApplyHazardTo(Component target)
    {
        var manager = TimeRewindManager.Instance;
        return manager == null || manager.ShouldAdvanceWorldSimulation(target);
    }

    private bool TryApplyHazardToTarget(Collider2D other, bool requireImmuneTarget, bool playSourceAudio)
    {
        if (other == null || other.isTrigger ||
            (requireImmuneTarget && other.GetComponentInParent<IgnoreTimeRewind>() == null))
        {
            return false;
        }

        var player = FindPlayer(other);
        if (player != null)
        {
            if (player.IsDead || !ShouldApplyHazardTo(player))
            {
                return false;
            }

            player.Die();
            if (playSourceAudio)
            {
                PlayRandomClip(playerHitClips);
            }

            return true;
        }

        var enemy = FindEnemy(other);
        if (enemy == null || enemy.IsDead || !ShouldApplyHazardTo(enemy))
        {
            return false;
        }

        enemy.Die();
        if (playSourceAudio)
        {
            PlayRandomClip(otherCharacterHitClips);
        }

        return true;
    }

    private void PlayRandomClip(AudioClip[] clips)
    {
        if (audioSource == null || clips == null || clips.Length == 0)
        {
            return;
        }

        var validClipCount = 0;
        for (var i = 0; i < clips.Length; i++)
        {
            if (clips[i] != null)
            {
                validClipCount++;
            }
        }

        if (validClipCount == 0)
        {
            return;
        }

        var selectedClipIndex = Random.Range(0, validClipCount);
        for (var i = 0; i < clips.Length; i++)
        {
            var clip = clips[i];
            if (clip == null)
            {
                continue;
            }

            if (selectedClipIndex-- == 0)
            {
                PcmSfx.Play(clip, transform.position, audioSource);
                return;
            }
        }
    }
}
