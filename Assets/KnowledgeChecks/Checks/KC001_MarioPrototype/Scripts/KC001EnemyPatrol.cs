using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class KC001EnemyPatrol : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField] private float leftBoundary = -9f;
    [SerializeField] private float rightResetX = 9f;

    private Vector3 spawnPosition;
    private float lockedY;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;

    public bool IsDead { get; private set; }

    private void Awake()
    {
        spawnPosition = transform.position;
        lockedY = transform.position.y;
        bodyCollider = GetComponent<Collider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
    }

    private void Update()
    {
        if (IsDead)
        {
            return;
        }

        var nextPosition = transform.position;
        nextPosition.x -= moveSpeed * Time.deltaTime;

        if (nextPosition.x < leftBoundary)
        {
            nextPosition.x = rightResetX;
        }

        nextPosition.y = lockedY;
        transform.position = nextPosition;
    }

    public void Die()
    {
        if (IsDead)
        {
            return;
        }

        IsDead = true;

        if (bodyCollider != null)
        {
            bodyCollider.enabled = false;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = false;
        }
    }

    public void ResetCheck()
    {
        IsDead = false;
        transform.position = spawnPosition;

        if (bodyCollider != null)
        {
            bodyCollider.enabled = true;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
        }
    }
}
