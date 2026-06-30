using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyPatrol), typeof(Animator))]
public sealed class EnemyPatrolAnimationDriver : MonoBehaviour
{
    private static readonly int DeadHash = Animator.StringToHash("Dead");
    private static readonly int GroundedHash = Animator.StringToHash("Grounded");

    [SerializeField] private EnemyPatrol enemyPatrol;
    [SerializeField] private Animator animator;

    private void Awake()
    {
        ResolveReferences();
        ApplyAnimationState();
    }

    private void OnEnable()
    {
        ResolveReferences();
        ApplyAnimationState();
    }

    private void OnValidate()
    {
        ResolveReferences();
    }

    private void Update()
    {
        ResolveReferences();

        var manager = TimeRewindManager.Instance;
        if (manager != null && manager.IsRewindingFor(this))
        {
            return;
        }

        ApplyAnimationState();
    }

    private void ResolveReferences()
    {
        enemyPatrol = enemyPatrol != null ? enemyPatrol : GetComponent<EnemyPatrol>();
        animator = animator != null ? animator : GetComponent<Animator>();
    }

    private void ApplyAnimationState()
    {
        if (enemyPatrol == null || animator == null)
        {
            return;
        }

        animator.SetBool(DeadHash, enemyPatrol.IsDead);
        animator.SetBool(GroundedHash, !enemyPatrol.IsDead && enemyPatrol.IsGroundedForAnimation);
    }
}
