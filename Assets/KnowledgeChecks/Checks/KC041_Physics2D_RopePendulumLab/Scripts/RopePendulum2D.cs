using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RopePendulum2D : MonoBehaviour
{
    private sealed class RopeSegment
    {
        public Rigidbody2D body;
        public CircleCollider2D collider;
        public DistanceJoint2D joint;
    }

    [Header("Scene References")]
    [SerializeField] private Transform anchor;
    [SerializeField] private Rigidbody2D anchorBody;
    [SerializeField] private Rigidbody2D payloadBody;
    [SerializeField] private BoxCollider2D payloadCollider;
    [SerializeField] private LineRenderer ropeLine;

    [Header("Rope")]
    [SerializeField, Min(2)] private int ropeSegmentCount = 12;
    [SerializeField, Min(0.05f)] private float ropeSegmentLength = 0.28f;
    [SerializeField, Min(0.01f)] private float ropeThickness = 0.07f;
    [SerializeField, Min(0.001f)] private float ropeSegmentMass = 0.05f;
    [SerializeField, Min(0f)] private float ropeGravityScale = 1f;
    [SerializeField, Min(0f)] private float ropeLinearDamping = 0.03f;
    [SerializeField, Min(0f)] private float ropeAngularDamping = 0.08f;

    [Header("Length Constraint")]
    [SerializeField] private bool enableHardLengthConstraint = true;
    [SerializeField, Min(0.0001f)] private float maxLengthError = 0.003f;
    [SerializeField] private bool logLengthConstraintWarnings;

    [Header("Physics Quality")]
    [SerializeField] private bool useLocalPhysicsSubsteps = true;
    [SerializeField, Range(1, 12)] private int physicsSubsteps = 8;

    [Header("Payload")]
    [SerializeField, Min(0.01f)] private float payloadMass = 1f;
    [SerializeField] private float initialHorizontalVelocity = 3f;
    [SerializeField] private bool launchOnStart = true;

    [Header("Diagnostics")]
    [SerializeField] private float nominalRopeLength;
    [SerializeField] private float currentRopeLength;
    [SerializeField] private float maxJointError;

    private readonly List<RopeSegment> segments = new();
    private Transform segmentRoot;
    private DistanceJoint2D payloadSegmentJoint;
    private DistanceJoint2D payloadLengthJoint;
    private float lastLengthWarningTime = float.NegativeInfinity;
    private SimulationMode2D previousSimulationMode;
    private bool ownsPhysicsSimulation;
    private float simulationAccumulator;

    private void Awake()
    {
        ResolveReferences();
        BuildRope();
        ResetToInitialState();
    }

    private void Start()
    {
        EnableLocalPhysicsSubsteps();

        if (launchOnStart)
        {
            LaunchWithConfiguredVelocity();
        }
    }

    private void LateUpdate()
    {
        UpdateLengthDiagnostics();
        UpdateRopeLine();
        LogLengthConstraintWarningIfNeeded();
    }

    private void Update()
    {
        if (!ownsPhysicsSimulation)
        {
            return;
        }

        simulationAccumulator += Time.deltaTime;
        var fixedStep = Time.fixedDeltaTime;
        while (simulationAccumulator >= fixedStep)
        {
            var substep = fixedStep / physicsSubsteps;
            for (var i = 0; i < physicsSubsteps; i++)
            {
                Physics2D.Simulate(substep);
            }

            simulationAccumulator -= fixedStep;
        }
    }

    private void OnDisable()
    {
        RestorePhysicsSimulation();
    }

    private void OnValidate()
    {
        ropeSegmentCount = Mathf.Max(2, ropeSegmentCount);
        ropeSegmentLength = Mathf.Max(0.05f, ropeSegmentLength);
        ropeThickness = Mathf.Max(0.01f, ropeThickness);
        ropeSegmentMass = Mathf.Max(0.001f, ropeSegmentMass);
        payloadMass = Mathf.Max(0.01f, payloadMass);
        maxLengthError = Mathf.Max(0.0001f, maxLengthError);
        physicsSubsteps = Mathf.Clamp(physicsSubsteps, 1, 12);
    }

    [ContextMenu("Reset Pendulum")]
    public void ResetToInitialState()
    {
        if (anchor == null || payloadBody == null || segments.Count == 0)
        {
            return;
        }

        var anchorPosition = (Vector2)anchor.position;
        for (var i = 0; i < segments.Count; i++)
        {
            var body = segments[i].body;
            body.position = anchorPosition + Vector2.down * ropeSegmentLength * (i + 0.5f);
            body.rotation = 0f;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.Sleep();
        }

        payloadBody.mass = payloadMass;
        payloadBody.position = anchorPosition + Vector2.down * (ropeSegmentLength * segments.Count + GetPayloadWorldHalfHeight());
        payloadBody.rotation = 0f;
        payloadBody.linearVelocity = Vector2.zero;
        payloadBody.angularVelocity = 0f;
        payloadBody.Sleep();

        ConfigurePayloadLengthJoint();
        Physics2D.SyncTransforms();
        UpdateLengthDiagnostics();
        UpdateRopeLine();
    }

    [ContextMenu("Launch With Configured Velocity")]
    public void LaunchWithConfiguredVelocity()
    {
        ResetToInitialState();
        if (payloadBody == null)
        {
            return;
        }

        payloadBody.WakeUp();
        payloadBody.linearVelocity = new Vector2(initialHorizontalVelocity, 0f);
    }

    [ContextMenu("Rebuild Rope")]
    public void RebuildRope()
    {
        ResolveReferences();
        BuildRope();
        ResetToInitialState();
    }

    private void BuildRope()
    {
        ClearSegments();
        if (anchor == null || anchorBody == null || payloadBody == null || payloadCollider == null)
        {
            return;
        }

        segmentRoot = new GameObject("RopeSegments").transform;
        segmentRoot.SetParent(transform, false);

        Rigidbody2D previousBody = anchorBody;
        CircleCollider2D previousCollider = null;
        for (var i = 0; i < ropeSegmentCount; i++)
        {
            var segmentObject = new GameObject($"RopeSegment_{i:00}");
            segmentObject.transform.SetParent(segmentRoot, false);
            segmentObject.transform.position = anchor.position + Vector3.down * ropeSegmentLength * (i + 0.5f);

            var body = segmentObject.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Dynamic;
            body.mass = ropeSegmentMass;
            body.gravityScale = ropeGravityScale;
            body.linearDamping = ropeLinearDamping;
            body.angularDamping = ropeAngularDamping;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            var collider = segmentObject.AddComponent<CircleCollider2D>();
            collider.radius = ropeThickness * 0.5f;

            var joint = segmentObject.AddComponent<DistanceJoint2D>();
            ConfigureRopeLink(
                joint,
                previousBody,
                i == 0 ? previousBody.transform.InverseTransformPoint(anchor.position) : Vector2.zero,
                i == 0 ? ropeSegmentLength * 0.5f : ropeSegmentLength);

            if (previousCollider != null)
            {
                Physics2D.IgnoreCollision(previousCollider, collider, true);
            }

            segments.Add(new RopeSegment { body = body, collider = collider, joint = joint });
            previousBody = body;
            previousCollider = collider;
        }

        payloadSegmentJoint ??= payloadBody.gameObject.AddComponent<DistanceJoint2D>();
        ConfigureRopeLink(payloadSegmentJoint, previousBody, Vector2.zero, ropeSegmentLength * 0.5f);
        payloadSegmentJoint.anchor = new Vector2(0f, GetPayloadLocalHalfHeight());

        if (previousCollider != null)
        {
            Physics2D.IgnoreCollision(previousCollider, payloadCollider, true);
        }

        payloadLengthJoint ??= payloadBody.gameObject.AddComponent<DistanceJoint2D>();
        ConfigurePayloadLengthJoint();
    }

    private void ConfigureRopeLink(DistanceJoint2D joint, Rigidbody2D connectedBody, Vector2 connectedAnchor, float maximumDistance)
    {
        joint.autoConfigureConnectedAnchor = false;
        joint.autoConfigureDistance = false;
        joint.anchor = Vector2.zero;
        joint.connectedBody = connectedBody;
        joint.connectedAnchor = connectedAnchor;
        joint.distance = maximumDistance;
        joint.maxDistanceOnly = true;
        joint.enableCollision = false;
    }

    private void ConfigurePayloadLengthJoint()
    {
        if (payloadLengthJoint == null || anchorBody == null || payloadBody == null)
        {
            return;
        }

        payloadLengthJoint.autoConfigureConnectedAnchor = false;
        payloadLengthJoint.autoConfigureDistance = false;
        payloadLengthJoint.anchor = new Vector2(0f, GetPayloadLocalHalfHeight());
        payloadLengthJoint.connectedBody = anchorBody;
        payloadLengthJoint.connectedAnchor = anchorBody.transform.InverseTransformPoint(anchor.position);
        payloadLengthJoint.distance = GetNominalRopeLength() + maxLengthError;
        payloadLengthJoint.maxDistanceOnly = true;
        payloadLengthJoint.enableCollision = false;
        payloadLengthJoint.enabled = enableHardLengthConstraint;
    }

    private void ClearSegments()
    {
        foreach (var segment in segments)
        {
            if (segment.body != null)
            {
                Destroy(segment.body.gameObject);
            }
        }

        segments.Clear();
        if (segmentRoot != null)
        {
            Destroy(segmentRoot.gameObject);
            segmentRoot = null;
        }
    }

    private void UpdateRopeLine()
    {
        if (ropeLine == null || anchor == null || payloadBody == null)
        {
            return;
        }

        ropeLine.positionCount = segments.Count + 2;
        ropeLine.SetPosition(0, anchor.position);
        for (var i = 0; i < segments.Count; i++)
        {
            ropeLine.SetPosition(i + 1, segments[i].body.position);
        }

        ropeLine.SetPosition(segments.Count + 1, payloadBody.transform.TransformPoint(0f, GetPayloadLocalHalfHeight(), 0f));
    }

    private void UpdateLengthDiagnostics()
    {
        nominalRopeLength = GetNominalRopeLength();
        currentRopeLength = 0f;
        maxJointError = 0f;
        if (anchor == null || payloadBody == null || segments.Count == 0)
        {
            return;
        }

        var previousPoint = (Vector2)anchor.position;
        foreach (var segment in segments)
        {
            var point = segment.body.position;
            currentRopeLength += Vector2.Distance(previousPoint, point);
            maxJointError = Mathf.Max(maxJointError, GetDistanceExcess(segment.joint));
            previousPoint = point;
        }

        var payloadTop = (Vector2)payloadBody.transform.TransformPoint(0f, GetPayloadLocalHalfHeight(), 0f);
        currentRopeLength += Vector2.Distance(previousPoint, payloadTop);
        maxJointError = Mathf.Max(maxJointError, GetDistanceExcess(payloadSegmentJoint));
    }

    private void LogLengthConstraintWarningIfNeeded()
    {
        if (!logLengthConstraintWarnings || currentRopeLength <= nominalRopeLength + maxLengthError || Time.time - lastLengthWarningTime < 1f)
        {
            return;
        }

        lastLengthWarningTime = Time.time;
        Debug.LogWarning(
            $"[RopePendulum2D] Rope length exceeded tolerance. Current={currentRopeLength:F4}, Nominal={nominalRopeLength:F4}, MaxJointError={maxJointError:F4}",
            this);
    }

    private float GetDistanceExcess(DistanceJoint2D joint)
    {
        if (joint == null || joint.connectedBody == null)
        {
            return 0f;
        }

        var currentDistance = Vector2.Distance(
            joint.transform.TransformPoint(joint.anchor),
            joint.connectedBody.transform.TransformPoint(joint.connectedAnchor));
        return Mathf.Max(0f, currentDistance - joint.distance);
    }

    private float GetNominalRopeLength()
    {
        return ropeSegmentCount * ropeSegmentLength;
    }

    private float GetPayloadLocalHalfHeight()
    {
        return payloadCollider != null ? payloadCollider.size.y * 0.5f : 0.3f;
    }

    private float GetPayloadWorldHalfHeight()
    {
        return GetPayloadLocalHalfHeight() * Mathf.Abs(payloadBody.transform.lossyScale.y);
    }

    private void ResolveReferences()
    {
        if (anchorBody == null && anchor != null)
        {
            anchorBody = anchor.GetComponent<Rigidbody2D>();
        }

        if (payloadBody == null)
        {
            var payload = GameObject.Find("Payload");
            payloadBody = payload != null ? payload.GetComponent<Rigidbody2D>() : null;
        }

        if (payloadCollider == null && payloadBody != null)
        {
            payloadCollider = payloadBody.GetComponent<BoxCollider2D>();
        }

        if (ropeLine == null)
        {
            ropeLine = GetComponent<LineRenderer>();
        }
    }

    private void EnableLocalPhysicsSubsteps()
    {
        if (!Application.isPlaying || !useLocalPhysicsSubsteps || ownsPhysicsSimulation)
        {
            return;
        }

        previousSimulationMode = Physics2D.simulationMode;
        Physics2D.simulationMode = SimulationMode2D.Script;
        ownsPhysicsSimulation = true;
        simulationAccumulator = 0f;
    }

    private void RestorePhysicsSimulation()
    {
        if (!ownsPhysicsSimulation)
        {
            return;
        }

        Physics2D.simulationMode = previousSimulationMode;
        ownsPhysicsSimulation = false;
        simulationAccumulator = 0f;
    }
}
