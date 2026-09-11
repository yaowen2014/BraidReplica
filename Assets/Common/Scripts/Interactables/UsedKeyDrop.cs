using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(SpriteRenderer))]
public sealed class UsedKeyDrop : MonoBehaviour, IRewindable
{
    private struct Snapshot
    {
        public bool IsDropped;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector2 LinearVelocity;
        public float AngularVelocity;
        public bool ColliderEnabled;
        public bool SpriteVisible;
        public bool Simulated;
    }

    private sealed class SnapshotCodec : IRewindStateCodec<Snapshot>
    {
        public string CodecId=>"used-key-drop/v1"; public int Version=>1; public int KeyframeInterval=>300;
        public bool StatesEqual(in Snapshot a,in Snapshot b)=>a.IsDropped==b.IsDropped&&a.Position==b.Position&&a.Rotation==b.Rotation&&a.LinearVelocity==b.LinearVelocity&&a.AngularVelocity==b.AngularVelocity&&a.ColliderEnabled==b.ColliderEnabled&&a.SpriteVisible==b.SpriteVisible&&a.Simulated==b.Simulated;
        public void WriteKeyframe(in Snapshot a,in Snapshot b,RewindStateWriter w){Write(in a,w);Write(in b,w);} public void WriteDifference(in Snapshot a,in Snapshot b,RewindStateWriter w){WriteKeyframe(in a,in b,w);}
        public void ApplyKeyframe(ref Snapshot s,ref RewindStateReader r,bool f){var a=Read(ref r);var b=Read(ref r);s=f?b:a;} public void ApplyDifference(ref Snapshot s,ref RewindStateReader r,bool f)=>ApplyKeyframe(ref s,ref r,f);
        private static void Write(in Snapshot s,RewindStateWriter w){w.WriteBool(s.IsDropped);w.WriteVector3(s.Position);w.WriteQuaternion(s.Rotation);w.WriteVector2(s.LinearVelocity);w.WriteSingle(s.AngularVelocity);w.WriteBool(s.ColliderEnabled);w.WriteBool(s.SpriteVisible);w.WriteBool(s.Simulated);} private static Snapshot Read(ref RewindStateReader r)=>new(){IsDropped=r.ReadBool(),Position=r.ReadVector3(),Rotation=r.ReadQuaternion(),LinearVelocity=r.ReadVector2(),AngularVelocity=r.ReadSingle(),ColliderEnabled=r.ReadBool(),SpriteVisible=r.ReadBool(),Simulated=r.ReadBool()};
    }

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private SpriteRenderer spriteRenderer;
    private RewindStateTimeline<Snapshot> history;
    private readonly HashSet<Collider2D> ignoredCharacterColliders = new();
    private bool isDropped;
    private bool registeredWithManager;
    private bool rewindEndSimulatedState;

    public bool IsDropped => isDropped;

    private void Awake()
    {
        ResolveReferences();
        TryInitializeRewind();
        HideImmediate();
    }

    private void OnEnable()
    {
        ResolveReferences();
        TryInitializeRewind();
    }

    private void Update()
    {
        TryInitializeRewind();
        SyncCharacterCollisionIgnores();
    }

    private void OnDisable()
    {
        RestoreIgnoredCharacterCollisions();

        if (registeredWithManager && TimeRewindManager.Instance != null)
        {
            TimeRewindManager.Instance.Unregister(this);
        }

        registeredWithManager = false;
    }

    private void Reset()
    {
        ResolveReferences();
        ApplyEditorDefaults();
        HideImmediate();
    }

    private void OnValidate()
    {
        ResolveReferences();
        ApplyEditorDefaults();
    }

    public void DropAt(Vector3 worldPosition, Collider2D sourceCharacterCollider)
    {
        ResolveReferences();

        isDropped = true;
        transform.SetPositionAndRotation(worldPosition, Quaternion.identity);
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;

        rewindEndSimulatedState = true;
        bodyCollider.enabled = true;
        spriteRenderer.enabled = true;
        body.simulated = true;
        RefreshIgnoredCharacterColliders(sourceCharacterCollider);
    }

    public void HideImmediate()
    {
        ResolveReferences();
        RestoreIgnoredCharacterCollisions();

        isDropped = false;
        transform.rotation = Quaternion.identity;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;

        rewindEndSimulatedState = false;
        bodyCollider.enabled = false;
        spriteRenderer.enabled = false;
        body.simulated = false;
    }

    public void CaptureSnapshot()
    {
        TryInitializeRewind();
        if (history == null)
        {
            return;
        }

        history.Capture(CreateSnapshot());
    }

    public void StepBackward()
    {
        var snapshot=CreateSnapshot();
        if (history == null || !history.Restore(true,ref snapshot))
        {
            return;
        }

        ApplySnapshot(snapshot);
    }

    public void StepForward()
    {
        var snapshot=CreateSnapshot();
        if (history == null || !history.Restore(false,ref snapshot))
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

        body.simulated = isDropped && rewindEndSimulatedState;
        SyncCharacterCollisionIgnores();
    }

    private void ApplySnapshot(in Snapshot snapshot)
    {
        ResolveReferences();

        isDropped = snapshot.IsDropped;
        transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
        body.linearVelocity = snapshot.LinearVelocity;
        body.angularVelocity = snapshot.AngularVelocity;
        rewindEndSimulatedState = snapshot.Simulated;

        bodyCollider.enabled = snapshot.ColliderEnabled;
        spriteRenderer.enabled = snapshot.SpriteVisible;
        body.simulated = false;
        SyncCharacterCollisionIgnores();
    }

    private void ResolveReferences()
    {
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }

        if (bodyCollider == null)
        {
            bodyCollider = GetComponent<Collider2D>();
        }

        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }
    }

    private void ApplyEditorDefaults()
    {
        if (bodyCollider != null)
        {
            bodyCollider.isTrigger = false;
        }
    }

    private void SyncCharacterCollisionIgnores()
    {
        if (isDropped && bodyCollider != null && bodyCollider.enabled)
        {
            RefreshIgnoredCharacterColliders(null);
            return;
        }

        RestoreIgnoredCharacterCollisions();
    }

    private void RefreshIgnoredCharacterColliders(Collider2D prioritizedCollider)
    {
        if (bodyCollider == null)
        {
            return;
        }

        var activeCharacterColliders = new HashSet<Collider2D>();
        AddCharacterCollider(prioritizedCollider, activeCharacterColliders);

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
                Physics2D.IgnoreCollision(bodyCollider, ignoredCollider, false);
            }

            staleColliders.Add(ignoredCollider);
        }

        for (var i = 0; i < staleColliders.Count; i++)
        {
            ignoredCharacterColliders.Remove(staleColliders[i]);
        }

        foreach (var characterCollider in activeCharacterColliders)
        {
            if (ignoredCharacterColliders.Contains(characterCollider))
            {
                continue;
            }

            Physics2D.IgnoreCollision(bodyCollider, characterCollider, true);
            ignoredCharacterColliders.Add(characterCollider);
        }
    }

    private void RestoreIgnoredCharacterCollisions()
    {
        if (bodyCollider == null || ignoredCharacterColliders.Count == 0)
        {
            return;
        }

        foreach (var characterCollider in ignoredCharacterColliders)
        {
            if (characterCollider == null)
            {
                continue;
            }

            Physics2D.IgnoreCollision(bodyCollider, characterCollider, false);
        }

        ignoredCharacterColliders.Clear();
    }

    private static void AddCharacterCollider(Collider2D collider, HashSet<Collider2D> targetSet)
    {
        if (collider == null || !collider.enabled)
        {
            return;
        }

        targetSet.Add(collider);
    }

    private Snapshot CreateSnapshot()=>new(){IsDropped=isDropped,Position=transform.position,Rotation=transform.rotation,LinearVelocity=body!=null?body.linearVelocity:Vector2.zero,AngularVelocity=body!=null?body.angularVelocity:0f,ColliderEnabled=bodyCollider!=null&&bodyCollider.enabled,SpriteVisible=spriteRenderer!=null&&spriteRenderer.enabled,Simulated=body!=null&&body.simulated};

    private void TryInitializeRewind()
    {
        var manager = TimeRewindManager.Instance;
        if (manager == null)
        {
            return;
        }

        if (!registeredWithManager)
        {
            manager.Register(this);
            registeredWithManager = true;
        }

        if (history == null)
        {
            history = new RewindStateTimeline<Snapshot>(this, manager.HistoryStore, new SnapshotCodec());
        }
    }
}
