using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AmbushRabbitEnemy), typeof(Animator))]
public sealed class AmbushRabbitAnimationDriver : MonoBehaviour
{
    private static readonly int HiddenStateHash = Animator.StringToHash("Base Layer.Hidden");
    private static readonly int ActivateStateHash = Animator.StringToHash("Base Layer.Activate");
    private static readonly int IdleStateHash = Animator.StringToHash("Base Layer.Idle");
    private static readonly int HorizontalJumpStateHash = Animator.StringToHash("Base Layer.HorizontalJump");
    private static readonly int AttackWindupStateHash = Animator.StringToHash("Base Layer.AttackWindup");
    private static readonly int AttackJumpStateHash = Animator.StringToHash("Base Layer.AttackJump");
    private static readonly int AttackRecoveryStateHash = Animator.StringToHash("Base Layer.AttackRecovery");
    private static readonly int DeadStateHash = Animator.StringToHash("Base Layer.Dead");

    [SerializeField] private AmbushRabbitEnemy ambushRabbitEnemy;
    [SerializeField] private Animator animator;

    private bool referencesInitialized;
    private AmbushRabbitEnemy.VisualState lastVisualState = (AmbushRabbitEnemy.VisualState)(-1);
    private int lastGroundJumpAnimationReplayVersion = -1;

    private void Awake()
    {
        EnsureReferences();
        ApplyVisualState(force: true);
    }

    private void OnEnable()
    {
        EnsureReferences();
        ApplyVisualState(force: true);
    }

    private void OnValidate()
    {
        referencesInitialized = false;
        EnsureReferences();
    }

    private void Update()
    {
        EnsureReferences();
        if (animator == null || ambushRabbitEnemy == null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            return;
        }

        ApplyVisualState(force: false);
    }

    private void EnsureReferences()
    {
        if (referencesInitialized)
        {
            return;
        }

        ambushRabbitEnemy = ambushRabbitEnemy != null ? ambushRabbitEnemy : GetComponent<AmbushRabbitEnemy>();
        animator = animator != null ? animator : GetComponent<Animator>();
        referencesInitialized = ambushRabbitEnemy != null && animator != null;
    }

    private void ApplyVisualState(bool force)
    {
        if (animator == null || ambushRabbitEnemy == null)
        {
            return;
        }

        var visualState = ambushRabbitEnemy.CurrentVisualState;
        var replayVersion = ambushRabbitEnemy.GroundJumpAnimationReplayVersion;
        if (!force &&
            visualState == lastVisualState &&
            replayVersion == lastGroundJumpAnimationReplayVersion)
        {
            return;
        }

        animator.Play(GetStateHash(visualState), 0, 0f);
        animator.Update(0f);
        lastVisualState = visualState;
        lastGroundJumpAnimationReplayVersion = replayVersion;
    }

    private static int GetStateHash(AmbushRabbitEnemy.VisualState visualState)
    {
        return visualState switch
        {
            AmbushRabbitEnemy.VisualState.Hidden => HiddenStateHash,
            AmbushRabbitEnemy.VisualState.Activate => ActivateStateHash,
            AmbushRabbitEnemy.VisualState.Idle => IdleStateHash,
            AmbushRabbitEnemy.VisualState.HorizontalJump => HorizontalJumpStateHash,
            AmbushRabbitEnemy.VisualState.AttackWindup => AttackWindupStateHash,
            AmbushRabbitEnemy.VisualState.AttackJump => AttackJumpStateHash,
            AmbushRabbitEnemy.VisualState.AttackRecovery => AttackRecoveryStateHash,
            AmbushRabbitEnemy.VisualState.Dead => DeadStateHash,
            _ => IdleStateHash
        };
    }
}
