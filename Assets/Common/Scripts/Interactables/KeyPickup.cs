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
        public long EnemyHolderObjectId;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        public string CodecId => "key-pickup/v1"; public int Version => 1; public int KeyframeInterval => 300;
        public bool StatesEqual(in Snapshot a,in Snapshot b)=>a.IsCollected==b.IsCollected&&a.PhysicsColliderEnabled==b.PhysicsColliderEnabled&&a.PickupTriggerEnabled==b.PickupTriggerEnabled&&a.SpriteVisible==b.SpriteVisible&&a.Position==b.Position&&a.Rotation==b.Rotation&&a.LinearVelocity==b.LinearVelocity&&a.AngularVelocity==b.AngularVelocity&&a.BodySimulated==b.BodySimulated&&a.EnemyHolderObjectId==b.EnemyHolderObjectId;
        public void WriteKeyframe(in Snapshot a,in Snapshot b,RewindStateWriter w){Write(in a,w);Write(in b,w);} public void WriteDifference(in Snapshot a,in Snapshot b,RewindStateWriter w){WriteKeyframe(in a,in b,w);}
        public void ApplyKeyframe(ref Snapshot s,ref RewindStateReader r,bool f){var a=Read(ref r);var b=Read(ref r);s=f?b:a;} public void ApplyDifference(ref Snapshot s,ref RewindStateReader r,bool f)=>ApplyKeyframe(ref s,ref r,f);
        private static void Write(in Snapshot s,RewindStateWriter w){w.WriteBool(s.IsCollected);w.WriteBool(s.PhysicsColliderEnabled);w.WriteBool(s.PickupTriggerEnabled);w.WriteBool(s.SpriteVisible);w.WriteVector3(s.Position);w.WriteQuaternion(s.Rotation);w.WriteVector2(s.LinearVelocity);w.WriteSingle(s.AngularVelocity);w.WriteBool(s.BodySimulated);w.WriteInt64(s.EnemyHolderObjectId);} private static Snapshot Read(ref RewindStateReader r)=>new(){IsCollected=r.ReadBool(),PhysicsColliderEnabled=r.ReadBool(),PickupTriggerEnabled=r.ReadBool(),SpriteVisible=r.ReadBool(),Position=r.ReadVector3(),Rotation=r.ReadQuaternion(),LinearVelocity=r.ReadVector2(),AngularVelocity=r.ReadSingle(),BodySimulated=r.ReadBool(),EnemyHolderObjectId=r.ReadInt64()};
    }

    [SerializeField, Min(0f)] private float dropGroundSearchDistance = 8f;
    [SerializeField, Min(0f)] private float dropGroundProbeHeight = 0.5f;
    [SerializeField, Min(0f)] private float dropGroundSurfacePadding = 0.02f;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip playerPickupClip;
    [SerializeField] private AudioClip playerExemptPickupClip;
    [SerializeField] private AudioClip enemyPickupClip;

    private RewindStateTimeline<Snapshot> history;
    private Rigidbody2D body;
    private Collider2D physicsCollider;
    private Collider2D pickupTrigger;
    private SpriteRenderer spriteRenderer;
    private EnemyKeyState enemyHolder;
    private readonly HashSet<Collider2D> ignoredDynamicColliders = new();
    private bool rewindEndSimulatedState;

    public bool IsCollected { get; private set; }
    public EnemyKeyState EnemyHolder => enemyHolder;

    private void Awake()
    {
        ResolveReferences();
        rewindEndSimulatedState = body != null && body.simulated;
        EnsureHistory();
    }

    private void OnEnable()
    {
        ResolveReferences();
        rewindEndSimulatedState = body != null && body.simulated;

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            manager.Register(this);
            EnsureHistory();
        }

        SyncDynamicCollisionIgnores();
    }

    private void OnDisable()
    {
        RestoreIgnoredDynamicCollisions();

        if (TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }
    }

    private void Update()
    {
        SyncDynamicCollisionIgnores();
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
        EnsureHistory();
        if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(true, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot = CreateSnapshot();
        if (history == null || !history.Restore(false, ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void OnRewindStart()
    {
        history?.BeginRestore(TimeRewindManager.Instance != null ? TimeRewindManager.Instance.CurrentTimelineFrameId : -1);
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
        SyncDynamicCollisionIgnores();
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
        SyncDynamicCollisionIgnores();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        ResolveReferences();

        IsCollected = snapshot.IsCollected;
        enemyHolder = ResolveEnemyHolder(snapshot.EnemyHolderObjectId);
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
        SyncDynamicCollisionIgnores();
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
            CollectForPlayer(ignoreTimeRewind);
            return;
        }

        var enemyKeyState = ResolveEnemyKeyState(other);
        if (enemyKeyState == null || !enemyKeyState.TryAcquireKey(this, ignoreTimeRewind))
        {
            return;
        }

        CollectForEnemy(enemyKeyState);
    }

    private void CollectForPlayer(bool ignoreTimeRewind)
    {
        PlayPickupClip(ignoreTimeRewind ? playerExemptPickupClip : playerPickupClip);
        IsCollected = true;
        enemyHolder = null;
        rewindEndSimulatedState = false;
        SetVisibility(false);
        SetColliderStates(false, false);
        SetBodySimulated(false);
        SyncDynamicCollisionIgnores();
    }

    private void CollectForEnemy(EnemyKeyState keyState)
    {
        PlayPickupClip(enemyPickupClip);
        IsCollected = true;
        enemyHolder = keyState;
        rewindEndSimulatedState = false;
        SetVisibility(false);
        SetColliderStates(false, false);
        SetBodySimulated(false);
        SyncDynamicCollisionIgnores();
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

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Application.isPlaying)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            SpatialSfxAudio.Apply(audioSource);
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

    private void PlayPickupClip(AudioClip clip)
    {
        if (audioSource == null || clip == null)
        {
            return;
        }

        audioSource.PlayOneShot(clip);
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

    private void SyncDynamicCollisionIgnores()
    {
        if (physicsCollider != null && physicsCollider.enabled)
        {
            RefreshIgnoredDynamicColliders();
            return;
        }

        RestoreIgnoredDynamicCollisions();
    }

    private void RefreshIgnoredDynamicColliders()
    {
        if (physicsCollider == null)
        {
            return;
        }

        var activeDynamicColliders = new HashSet<Collider2D>();

        var players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (var i = 0; i < players.Length; i++)
        {
            AddIgnoredDynamicCollider(players[i] != null ? players[i].GetComponent<Collider2D>() : null, activeDynamicColliders);
        }

        var enemies = FindObjectsByType<EnemyPatrol>(FindObjectsSortMode.None);
        for (var i = 0; i < enemies.Length; i++)
        {
            AddIgnoredDynamicCollider(enemies[i] != null ? enemies[i].GetComponent<Collider2D>() : null, activeDynamicColliders);
        }

        var ambushRabbits = FindObjectsByType<AmbushRabbitEnemy>(FindObjectsSortMode.None);
        for (var i = 0; i < ambushRabbits.Length; i++)
        {
            AddIgnoredDynamicCollider(ambushRabbits[i] != null ? ambushRabbits[i].GetComponent<Collider2D>() : null, activeDynamicColliders);
        }

        var projectiles = FindObjectsByType<CannonProjectile>(FindObjectsSortMode.None);
        for (var i = 0; i < projectiles.Length; i++)
        {
            AddIgnoredDynamicCollider(projectiles[i] != null ? projectiles[i].GetComponent<Collider2D>() : null, activeDynamicColliders);
        }

        var staleColliders = new List<Collider2D>();
        foreach (var ignoredCollider in ignoredDynamicColliders)
        {
            if (activeDynamicColliders.Contains(ignoredCollider))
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
            ignoredDynamicColliders.Remove(staleColliders[i]);
        }
    }

    private void RestoreIgnoredDynamicCollisions()
    {
        if (physicsCollider == null)
        {
            ignoredDynamicColliders.Clear();
            return;
        }

        foreach (var ignoredCollider in ignoredDynamicColliders)
        {
            if (ignoredCollider != null)
            {
                Physics2D.IgnoreCollision(physicsCollider, ignoredCollider, false);
            }
        }

        ignoredDynamicColliders.Clear();
    }

    private void AddIgnoredDynamicCollider(Collider2D collider, HashSet<Collider2D> activeDynamicColliders)
    {
        if (collider == null || physicsCollider == null || !activeDynamicColliders.Add(collider))
        {
            return;
        }

        Physics2D.IgnoreCollision(physicsCollider, collider, true);
        ignoredDynamicColliders.Add(collider);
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

    private Snapshot CreateSnapshot()
    {
        var holderId = 0L;
        var manager = TimeRewindManager.Instance;
        if (enemyHolder != null && manager != null) manager.HistoryStore.TryGetObjectId(enemyHolder, out holderId);
        return new Snapshot { IsCollected=IsCollected, PhysicsColliderEnabled=physicsCollider!=null&&physicsCollider.enabled, PickupTriggerEnabled=pickupTrigger!=null&&pickupTrigger.enabled, SpriteVisible=spriteRenderer!=null&&spriteRenderer.enabled, Position=transform.position, Rotation=transform.rotation, LinearVelocity=body!=null?body.linearVelocity:Vector2.zero, AngularVelocity=body!=null?body.angularVelocity:0f, BodySimulated=body!=null&&body.simulated, EnemyHolderObjectId=holderId };
    }

    private static EnemyKeyState ResolveEnemyHolder(long objectId)
    {
        var manager = TimeRewindManager.Instance;
        return manager != null && objectId != 0 && manager.HistoryStore.TryGetRewindable(objectId, out var rewindable) ? rewindable as EnemyKeyState : null;
    }

    private void EnsureHistory()
    {
        if (history != null)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
        }
    }
}
