using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
public sealed class KeyPickup : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool IsCollected;
        public bool PhysicsColliderEnabled;
        public bool PickupTriggerEnabled;
        public bool SpriteVisible;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public bool BodySimulated;
        public EnemyKeyState EnemyHolder;
    }

    [SerializeField, Min(0f)] private float dropGroundSearchDistance = 8f;
    [SerializeField, Min(0f)] private float dropGroundProbeHeight = 0.5f;
    [SerializeField, Min(0f)] private float dropGroundSurfacePadding = 0.02f;

    private RewindBuffer<Snapshot> buffer;
    private Rigidbody2D body;
    private Collider2D physicsCollider;
    private Collider2D pickupTrigger;
    private SpriteRenderer spriteRenderer;
    private EnemyKeyState enemyHolder;
    private readonly HashSet<Collider2D> ignoredCharacterColliders = new();
    private bool rewindEndSimulatedState;

    public bool IsCollected { get; private set; }
    public EnemyKeyState EnemyHolder => enemyHolder;

    private void Awake()
    {
        ResolveReferences();
        rewindEndSimulatedState = body != null && body.simulated;
        EnsureBuffer();
    }

    private void OnEnable()
    {
        ResolveReferences();
        rewindEndSimulatedState = body != null && body.simulated;

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureBuffer();
        }

        SyncCharacterCollisionIgnores();
    }

    private void OnDisable()
    {
        RestoreIgnoredCharacterCollisions();

        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void Update()
    {
        SyncCharacterCollisionIgnores();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryCollect(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryCollect(other);
    }

    public void CaptureSnapshot()
    {
        EnsureBuffer();
        if (buffer == null)
        {
            return;
        }

        var snapshot = new Snapshot
        {
            IsCollected = IsCollected,
            PhysicsColliderEnabled = physicsCollider != null && physicsCollider.enabled,
            PickupTriggerEnabled = pickupTrigger != null && pickupTrigger.enabled,
            SpriteVisible = spriteRenderer != null && spriteRenderer.enabled,
            Position = transform.position,
            Rotation = transform.rotation,
            LinearVelocity = body != null ? body.linearVelocity : Vector2.zero,
            AngularVelocity = body != null ? body.angularVelocity : 0f,
            BodySimulated = body != null && body.simulated,
            EnemyHolder = enemyHolder
        };
        buffer.Push(in snapshot);
    }

    public void StepBackward()
    {
        if (buffer == null || !buffer.TryStepBackward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        if (buffer == null || !buffer.TryStepForward(out var snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        if (body == null)
        {
            return;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        body.simulated = false;
    }

    public void OnRewindEnd()
    {
        if (body == null)
        {
            return;
        }

        body.simulated = rewindEndSimulatedState;
        SyncCharacterCollisionIgnores();
    }

    public void ReleaseToScene(Vector3 preferredWorldPosition)
    {
        ResolveReferences();

        enemyHolder = null;
        IsCollected = false;
        transform.SetPositionAndRotation(ResolveDropPosition(preferredWorldPosition), Quaternion.identity);

        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        rewindEndSimulatedState = true;
        SetVisibility(true);
        SetColliderStates(true, true);
        SetBodySimulated(true);
        SyncCharacterCollisionIgnores();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        ResolveReferences();

        IsCollected = snapshot.IsCollected;
        enemyHolder = snapshot.EnemyHolder;
        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);

        if (body != null)
        {
            body.linearVelocity = snapshot.LinearVelocity;
            body.angularVelocity = snapshot.AngularVelocity;
        }

        rewindEndSimulatedState = snapshot.BodySimulated;
        SetColliderStates(snapshot.PhysicsColliderEnabled, snapshot.PickupTriggerEnabled);
        SetVisibility(snapshot.SpriteVisible);
        SetBodySimulated(false);
        SyncCharacterCollisionIgnores();
    }

    private void TryCollect(Collider2D other)
    {
        var manager = TimeRewindManager.Instance;
        if ((manager != null && !manager.ShouldAdvanceWorldSimulation(this)) || IsCollected)
        {
            return;
        }

        var ignoreTimeRewind = GetComponent<IgnoreTimeRewind>() != null;

        var playerKeyState = ResolvePlayerKeyState(other);
        if (playerKeyState != null && playerKeyState.TryAcquireKey(ignoreTimeRewind))
        {
            CollectForPlayer();
            return;
        }

        var enemyKeyState = ResolveEnemyKeyState(other);
        if (enemyKeyState == null || !enemyKeyState.TryAcquireKey(this, ignoreTimeRewind))
        {
            return;
        }

        CollectForEnemy(enemyKeyState);
    }

    private void CollectForPlayer()
    {
        IsCollected = true;
        enemyHolder = null;
        rewindEndSimulatedState = false;
        SetVisibility(false);
        SetColliderStates(false, false);
        SetBodySimulated(false);
        SyncCharacterCollisionIgnores();
    }

    private void CollectForEnemy(EnemyKeyState keyState)
    {
        IsCollected = true;
        enemyHolder = keyState;
        rewindEndSimulatedState = false;
        SetVisibility(false);
        SetColliderStates(false, false);
        SetBodySimulated(false);
        SyncCharacterCollisionIgnores();
    }

    private Vector3 ResolveDropPosition(Vector3 preferredWorldPosition)
    {
        ResolveReferences();

        var resolvedPosition = preferredWorldPosition;
        resolvedPosition.z = transform.position.z;

        var origin = preferredWorldPosition + Vector3.up * dropGroundProbeHeight;
        var hit = Physics2D.Raycast(origin, Vector2.down, dropGroundSearchDistance + dropGroundProbeHeight);
        if (hit.collider == null || hit.collider == pickupTrigger || hit.collider == physicsCollider || hit.collider.isTrigger)
        {
            return resolvedPosition;
        }

        var halfHeight = 0f;
        if (physicsCollider != null)
        {
            halfHeight = Mathf.Max(halfHeight, physicsCollider.bounds.extents.y);
        }

        if (spriteRenderer != null)
        {
            halfHeight = Mathf.Max(halfHeight, spriteRenderer.bounds.extents.y);
        }

        resolvedPosition.y = hit.point.y + halfHeight + dropGroundSurfacePadding;
        return resolvedPosition;
    }

    private void ResolveReferences()
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        if (physicsCollider == null || pickupTrigger == null)
        {
            var colliders = GetComponents<Collider2D>();
            for (var i = 0; i < colliders.Length; i++)
            {
                var collider = colliders[i];
                if (collider == null)
                {
                    continue;
                }

                if (collider.isTrigger)
                {
                    pickupTrigger ??= collider;
                }
                else
                {
                    physicsCollider ??= collider;
                }
            }
        }

        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        if (physicsCollider != null)
        {
            physicsCollider.isTrigger = false;
        }

        if (pickupTrigger != null)
        {
            pickupTrigger.isTrigger = true;
        }
    }

    private void SetColliderStates(bool physicsEnabled, bool pickupEnabled)
    {
        if (physicsCollider != null)
        {
            physicsCollider.enabled = physicsEnabled;
        }

        if (pickupTrigger != null)
        {
            pickupTrigger.enabled = pickupEnabled;
        }
    }

    private void SetVisibility(bool visible)
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = visible;
        }
    }

    private void SetBodySimulated(bool simulated)
    {
        if (body != null)
        {
            body.simulated = simulated;
        }
    }

    private void SyncCharacterCollisionIgnores()
    {
        if (physicsCollider != null && physicsCollider.enabled)
        {
            RefreshIgnoredCharacterColliders();
            return;
        }

        RestoreIgnoredCharacterCollisions();
    }

    private void RefreshIgnoredCharacterColliders()
    {
        if (physicsCollider == null)
        {
            return;
        }

        var activeCharacterColliders = new HashSet<Collider2D>();

        var players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (var i = 0; i < players.Length; i++)
        {
            AddCharacterCollider(players[i] != null ? players[i].GetComponent<Collider2D>() : null, activeCharacterColliders);
        }

        var enemies = FindObjectsByType<EnemyPatrol>(FindObjectsSortMode.None);
        for (var i = 0; i < enemies.Length; i++)
        {
            AddCharacterCollider(enemies[i] != null ? enemies[i].GetComponent<Collider2D>() : null, activeCharacterColliders);
        }

        var staleColliders = new List<Collider2D>();
        foreach (var ignoredCollider in ignoredCharacterColliders)
        {
            if (activeCharacterColliders.Contains(ignoredCollider))
            {
                continue;
            }

            if (ignoredCollider != null)
            {
                Physics2D.IgnoreCollision(physicsCollider, ignoredCollider, false);
            }

            staleColliders.Add(ignoredCollider);
        }

        for (var i = 0; i < staleColliders.Count; i++)
        {
            ignoredCharacterColliders.Remove(staleColliders[i]);
        }
    }

    private void RestoreIgnoredCharacterCollisions()
    {
        if (physicsCollider == null)
        {
            ignoredCharacterColliders.Clear();
            return;
        }

        foreach (var ignoredCollider in ignoredCharacterColliders)
        {
            if (ignoredCollider != null)
            {
                Physics2D.IgnoreCollision(physicsCollider, ignoredCollider, false);
            }
        }

        ignoredCharacterColliders.Clear();
    }

    private void AddCharacterCollider(Collider2D collider, HashSet<Collider2D> activeCharacterColliders)
    {
        if (collider == null || physicsCollider == null || !activeCharacterColliders.Add(collider))
        {
            return;
        }

        Physics2D.IgnoreCollision(physicsCollider, collider, true);
        ignoredCharacterColliders.Add(collider);
    }

    private static PlayerKeyState ResolvePlayerKeyState(Collider2D other)
    {
        if (other == null)
        {
            return null;
        }

        var keyState = other.GetComponent<PlayerKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            keyState = attachedBody.GetComponent<PlayerKeyState>();
            if (keyState != null)
            {
                return keyState;
            }
        }

        return other.GetComponentInParent<PlayerKeyState>();
    }

    private static EnemyKeyState ResolveEnemyKeyState(Collider2D other)
    {
        if (other == null)
        {
            return null;
        }

        var keyState = other.GetComponent<EnemyKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        var attachedBody = other.attachedRigidbody;
        if (attachedBody != null)
        {
            keyState = attachedBody.GetComponent<EnemyKeyState>();
            if (keyState != null)
            {
                return keyState;
            }
        }

        keyState = other.GetComponentInParent<EnemyKeyState>();
        if (keyState != null)
        {
            return keyState;
        }

        var enemyPatrol = other.GetComponent<EnemyPatrol>();
        if (enemyPatrol == null && attachedBody != null)
        {
            enemyPatrol = attachedBody.GetComponent<EnemyPatrol>();
        }

        if (enemyPatrol == null)
        {
            enemyPatrol = other.GetComponentInParent<EnemyPatrol>();
        }

        return enemyPatrol != null && Application.isPlaying
            ? enemyPatrol.gameObject.AddComponent<EnemyKeyState>()
            : null;
    }

    private void EnsureBuffer()
    {
        if (buffer != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            buffer = new RewindBuffer<Snapshot>(manager.BufferCapacity);
        }
    }
}
