using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class FuseBurnEffect : MonoBehaviour
{
    private const string PathRootName = "PathRoot";
    private const string NormalLineName = "NormalLine";
    private const string CharredLineName = "CharredLine";
    private const string SparkName = "Spark";
    private static readonly int BaseColorProperty = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorProperty = Shader.PropertyToID("_Color");
    private static readonly int CullProperty = Shader.PropertyToID("_Cull");

    private static Material cachedLineMaterial;
    private static Material cachedParticleMaterial;

    [SerializeField] private Transform pathRoot;
    [SerializeField] private Transform[] controlPoints;
    [SerializeField] private LineRenderer normalLine;
    [SerializeField] private LineRenderer charredLine;
    [SerializeField] private Transform sparkTransform;
    [SerializeField] private ParticleSystem sparkParticles;
    [SerializeField, Min(0.01f)] private float burnDuration = 2f;
    [SerializeField, Min(1)] private int samplesPerSegment = 12;
    [SerializeField] private Color normalColor = new Color(0.56f, 0.34f, 0.15f, 1f);
    [SerializeField] private Color charredColor = new Color(0.14f, 0.14f, 0.14f, 1f);
    [SerializeField] private Color sparkColor = new Color(1f, 0.58f, 0.15f, 1f);
    [SerializeField, Min(0.01f)] private float normalWidth = 0.18f;
    [SerializeField, Min(0.005f)] private float charredWidth = 0.1f;
    [SerializeField, Min(0.01f)] private float sparkSize = 0.18f;
    [SerializeField] private bool playOnStart;
    [SerializeField, Min(0f)] private float playOnStartDelay = 0.5f;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = 5;
    [SerializeField, Range(0f, 1f)] private float previewProgress;
    [SerializeField] private UnityEvent onBurnComplete;

    private readonly List<Vector3> sampledPoints = new List<Vector3>();
    private readonly List<float> cumulativeLengths = new List<float>();
    private readonly List<Vector3> localControlPoints = new List<Vector3>();
    private readonly List<Vector3> normalPoints = new List<Vector3>();
    private readonly List<Vector3> charredPoints = new List<Vector3>();

    private float currentProgress;
    private float pendingStartDelay;
    private float totalLength;
    private bool isBurning;
    private bool isWaitingToStart;

    public float CurrentProgress => currentProgress;
    public bool IsBurning => isBurning;

    private void Reset()
    {
        EnsureStructure();
        AutoAssignControlPoints();
        ApplyRendererSettings();
        RefreshVisuals(0f, false);
    }

    private void Awake()
    {
        EnsureReferences();
        ApplyRendererSettings();

        if (!Application.isPlaying)
        {
            RefreshVisuals(previewProgress, previewProgress > 0f && previewProgress < 1f);
            return;
        }

        ResetBurn();
        if (playOnStart)
        {
            QueueBurnStart(playOnStartDelay);
        }
    }

    private void OnEnable()
    {
        EnsureReferences();
        ApplyRendererSettings();

        if (Application.isPlaying)
        {
            return;
        }

        RefreshVisuals(previewProgress, previewProgress > 0f && previewProgress < 1f);
    }

    private void OnValidate()
    {
        burnDuration = Mathf.Max(0.01f, burnDuration);
        samplesPerSegment = Mathf.Max(1, samplesPerSegment);
        normalWidth = Mathf.Max(0.01f, normalWidth);
        charredWidth = Mathf.Max(0.005f, charredWidth);
        sparkSize = Mathf.Max(0.01f, sparkSize);
        playOnStartDelay = Mathf.Max(0f, playOnStartDelay);
        previewProgress = Mathf.Clamp01(previewProgress);

        EnsureReferences();
        ApplyRendererSettings();

        if (!Application.isPlaying)
        {
            RefreshVisuals(previewProgress, previewProgress > 0f && previewProgress < 1f);
        }
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        var manager = TimeRewindManager.Instance;
        if (manager != null && !manager.ShouldAdvanceWorldSimulation(this))
        {
            return;
        }

        if (isWaitingToStart)
        {
            pendingStartDelay -= Time.deltaTime;
            if (pendingStartDelay <= 0f)
            {
                StartBurn();
            }
        }

        if (!isBurning)
        {
            return;
        }

        if (burnDuration <= Mathf.Epsilon)
        {
            CompleteBurn();
            return;
        }

        currentProgress = Mathf.Clamp01(currentProgress + Time.deltaTime / burnDuration);
        RefreshVisuals(currentProgress, currentProgress < 1f);

        if (currentProgress >= 1f)
        {
            CompleteBurn();
        }
    }

    [ContextMenu("Start Burn")]
    public void StartBurn()
    {
        EnsureReferences();
        if (sampledPoints.Count < 2)
        {
            RebuildSampledPath();
        }

        if (sampledPoints.Count < 2)
        {
            return;
        }

        isWaitingToStart = false;
        pendingStartDelay = 0f;

        if (currentProgress >= 1f)
        {
            currentProgress = 0f;
        }

        isBurning = true;
        SetSparkVisible(true);
        if (sparkParticles != null)
        {
            sparkParticles.Play(true);
        }

        RefreshVisuals(currentProgress, true);
    }

    public void QueueBurnStart(float delay)
    {
        if (!Application.isPlaying)
        {
            StartBurn();
            return;
        }

        if (delay <= 0f)
        {
            StartBurn();
            return;
        }

        isWaitingToStart = true;
        pendingStartDelay = delay;
        isBurning = false;
        SetSparkVisible(false);
        if (sparkParticles != null)
        {
            sparkParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    [ContextMenu("Reset Burn")]
    public void ResetBurn()
    {
        isBurning = false;
        isWaitingToStart = false;
        pendingStartDelay = 0f;
        currentProgress = 0f;
        RefreshVisuals(0f, false);
    }

    public void SetProgress(float value)
    {
        isBurning = false;
        isWaitingToStart = false;
        pendingStartDelay = 0f;
        currentProgress = Mathf.Clamp01(value);
        previewProgress = currentProgress;
        RefreshVisuals(currentProgress, currentProgress > 0f && currentProgress < 1f);
    }

    public void SetBurnDuration(float duration)
    {
        burnDuration = Mathf.Max(0.01f, duration);
    }

    private void CompleteBurn()
    {
        isBurning = false;
        currentProgress = 1f;
        RefreshVisuals(1f, false);
        onBurnComplete?.Invoke();
    }

    private void RefreshVisuals(float progress, bool showSpark)
    {
        EnsureReferences();
        RebuildSampledPath();
        ApplyRendererSettings();

        UpdateNormalLine(progress);
        UpdateCharredLine(progress);
        UpdateSpark(progress, showSpark);
    }

    private void UpdateNormalLine(float progress)
    {
        if (normalLine == null)
        {
            return;
        }

        normalPoints.Clear();
        if (sampledPoints.Count < 2 || totalLength <= Mathf.Epsilon)
        {
            normalLine.positionCount = 0;
            return;
        }

        var startLength = totalLength * Mathf.Clamp01(progress);
        BuildSegmentPoints(startLength, totalLength, normalPoints);
        SetLinePoints(normalLine, normalPoints);
    }

    private void UpdateCharredLine(float progress)
    {
        if (charredLine == null)
        {
            return;
        }

        charredPoints.Clear();
        if (sampledPoints.Count < 2 || totalLength <= Mathf.Epsilon || progress <= 0f)
        {
            charredLine.positionCount = 0;
            return;
        }

        var targetLength = totalLength * Mathf.Clamp01(progress);
        BuildSegmentPoints(0f, targetLength, charredPoints);
        SetLinePoints(charredLine, charredPoints);
    }

    private void UpdateSpark(float progress, bool showSpark)
    {
        if (sparkTransform == null)
        {
            return;
        }

        var targetPoint = EvaluatePointAtDistance(totalLength * Mathf.Clamp01(progress));
        sparkTransform.localPosition = targetPoint;
        SetSparkVisible(showSpark);

        if (!showSpark)
        {
            if (sparkParticles != null)
            {
                sparkParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            return;
        }

        if (sparkParticles != null && !sparkParticles.isPlaying)
        {
            sparkParticles.Play(true);
        }
    }

    private void SetSparkVisible(bool visible)
    {
        if (sparkTransform == null)
        {
            return;
        }

        if (sparkTransform.gameObject.activeSelf != visible)
        {
            sparkTransform.gameObject.SetActive(visible);
        }
    }

    private void RebuildSampledPath()
    {
        sampledPoints.Clear();
        cumulativeLengths.Clear();
        localControlPoints.Clear();
        totalLength = 0f;

        if (controlPoints == null || controlPoints.Length < 2)
        {
            return;
        }

        for (var i = 0; i < controlPoints.Length; i++)
        {
            var point = controlPoints[i];
            if (point == null)
            {
                continue;
            }

            localControlPoints.Add(transform.InverseTransformPoint(point.position));
        }

        if (localControlPoints.Count < 2)
        {
            return;
        }

        AddSample(localControlPoints[0]);

        for (var i = 0; i < localControlPoints.Count - 1; i++)
        {
            var p0 = localControlPoints[Mathf.Max(i - 1, 0)];
            var p1 = localControlPoints[i];
            var p2 = localControlPoints[i + 1];
            var p3 = localControlPoints[Mathf.Min(i + 2, localControlPoints.Count - 1)];

            for (var step = 1; step <= samplesPerSegment; step++)
            {
                var t = step / (float)samplesPerSegment;
                AddSample(CatmullRom(p0, p1, p2, p3, t));
            }
        }
    }

    private void AddSample(Vector3 point)
    {
        if (sampledPoints.Count > 0 && (point - sampledPoints[sampledPoints.Count - 1]).sqrMagnitude <= 0.000001f)
        {
            return;
        }

        sampledPoints.Add(point);
        if (sampledPoints.Count == 1)
        {
            cumulativeLengths.Add(0f);
            return;
        }

        totalLength += Vector3.Distance(sampledPoints[sampledPoints.Count - 2], point);
        cumulativeLengths.Add(totalLength);
    }

    private Vector3 EvaluatePointAtDistance(float distance)
    {
        if (sampledPoints.Count == 0)
        {
            return Vector3.zero;
        }

        if (sampledPoints.Count == 1 || distance <= 0f)
        {
            return sampledPoints[0];
        }

        if (distance >= totalLength)
        {
            return sampledPoints[sampledPoints.Count - 1];
        }

        for (var i = 1; i < cumulativeLengths.Count; i++)
        {
            if (cumulativeLengths[i] < distance)
            {
                continue;
            }

            var startLength = cumulativeLengths[i - 1];
            var segmentLength = cumulativeLengths[i] - startLength;
            var t = segmentLength <= Mathf.Epsilon ? 0f : (distance - startLength) / segmentLength;
            return Vector3.Lerp(sampledPoints[i - 1], sampledPoints[i], Mathf.Clamp01(t));
        }

        return sampledPoints[sampledPoints.Count - 1];
    }

    private void EnsureReferences()
    {
        pathRoot = pathRoot != null ? pathRoot : transform.Find(PathRootName);
        normalLine = normalLine != null ? normalLine : FindChildLineRenderer(NormalLineName);
        charredLine = charredLine != null ? charredLine : FindChildLineRenderer(CharredLineName);
        sparkTransform = sparkTransform != null ? sparkTransform : transform.Find(SparkName);

        if (sparkParticles == null && sparkTransform != null)
        {
            sparkParticles = sparkTransform.GetComponent<ParticleSystem>();
        }

        if ((controlPoints == null || controlPoints.Length == 0) && pathRoot != null)
        {
            AutoAssignControlPoints();
        }
    }

    private void EnsureStructure()
    {
        EnsureReferences();

        if (pathRoot == null)
        {
            pathRoot = new GameObject(PathRootName).transform;
            pathRoot.SetParent(transform, false);
        }

        if (pathRoot.childCount == 0)
        {
            CreateControlPoint("ControlPoint_Bottom", new Vector3(-1f, -1.5f, 0f));
            CreateControlPoint("ControlPoint_01", new Vector3(-0.25f, -0.25f, 0f));
            CreateControlPoint("ControlPoint_02", new Vector3(0.4f, 1.1f, 0f));
            CreateControlPoint("ControlPoint_Top", new Vector3(1f, 2.5f, 0f));
        }

        if (normalLine == null)
        {
            normalLine = CreateLineRenderer(NormalLineName);
        }

        if (charredLine == null)
        {
            charredLine = CreateLineRenderer(CharredLineName);
        }

        if (sparkTransform == null)
        {
            var sparkObject = new GameObject(SparkName);
            sparkTransform = sparkObject.transform;
            sparkTransform.SetParent(transform, false);
            sparkParticles = sparkObject.AddComponent<ParticleSystem>();
        }
        else if (sparkParticles == null)
        {
            sparkParticles = sparkTransform.GetComponent<ParticleSystem>();
            if (sparkParticles == null)
            {
                sparkParticles = sparkTransform.gameObject.AddComponent<ParticleSystem>();
            }
        }

        AutoAssignControlPoints();
    }

    private void AutoAssignControlPoints()
    {
        if (pathRoot == null)
        {
            controlPoints = System.Array.Empty<Transform>();
            return;
        }

        var childCount = pathRoot.childCount;
        controlPoints = new Transform[childCount];
        for (var i = 0; i < childCount; i++)
        {
            controlPoints[i] = pathRoot.GetChild(i);
        }
    }

    private void CreateControlPoint(string pointName, Vector3 localPosition)
    {
        var point = new GameObject(pointName).transform;
        point.SetParent(pathRoot, false);
        point.localPosition = localPosition;
    }

    private LineRenderer CreateLineRenderer(string lineName)
    {
        var lineObject = new GameObject(lineName);
        lineObject.transform.SetParent(transform, false);
        return lineObject.AddComponent<LineRenderer>();
    }

    private LineRenderer FindChildLineRenderer(string childName)
    {
        var child = transform.Find(childName);
        return child != null ? child.GetComponent<LineRenderer>() : null;
    }

    private void ApplyRendererSettings()
    {
        ConfigureLineRenderer(normalLine, normalColor, normalWidth, sortingOrder);
        ConfigureLineRenderer(charredLine, charredColor, charredWidth, sortingOrder + 1);
        ConfigureSparkParticles();
    }

    private void ConfigureLineRenderer(LineRenderer line, Color color, float width, int order)
    {
        if (line == null)
        {
            return;
        }

        line.useWorldSpace = false;
        line.loop = false;
        line.alignment = LineAlignment.TransformZ;
        line.textureMode = LineTextureMode.Stretch;
        line.widthMultiplier = width;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.generateLightingData = false;
        line.sortingLayerName = sortingLayerName;
        line.sortingOrder = order;
        line.startColor = color;
        line.endColor = color;

        if (line.sharedMaterial == null)
        {
            line.sharedMaterial = GetOrCreateLineMaterial();
        }
    }

    private void ConfigureSparkParticles()
    {
        if (sparkParticles == null)
        {
            return;
        }

        var main = sparkParticles.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = 0.3f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(sparkSize * 0.45f, sparkSize);
        main.startColor = sparkColor;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 48;

        var emission = sparkParticles.emission;
        emission.enabled = true;
        emission.rateOverTime = 42f;

        var shape = sparkParticles.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = sparkSize * 0.05f;

        var velocityOverLifetime = sparkParticles.velocityOverLifetime;
        velocityOverLifetime.enabled = false;

        var noise = sparkParticles.noise;
        noise.enabled = false;

        var colorOverLifetime = sparkParticles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var sparkGradient = new Gradient();
        sparkGradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.Lerp(sparkColor, Color.white, 0.35f), 0f),
                new GradientColorKey(sparkColor, 0.6f),
                new GradientColorKey(new Color(0.22f, 0.22f, 0.22f, 1f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.9f, 0.45f),
                new GradientAlphaKey(0f, 1f)
            });
        colorOverLifetime.color = sparkGradient;

        var sizeOverLifetime = sparkParticles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));

        var renderer = sparkParticles.GetComponent<ParticleSystemRenderer>();
        if (renderer != null)
        {
            renderer.sortingLayerName = sortingLayerName;
            renderer.sortingOrder = sortingOrder + 2;
            if (renderer.sharedMaterial == null)
            {
                renderer.sharedMaterial = GetOrCreateParticleMaterial();
            }
        }
    }

    private static void SetLinePoints(LineRenderer line, List<Vector3> points)
    {
        if (line == null)
        {
            return;
        }

        line.positionCount = points.Count;
        for (var i = 0; i < points.Count; i++)
        {
            line.SetPosition(i, points[i]);
        }
    }

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        return 0.5f * ((2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    private void BuildSegmentPoints(float startDistance, float endDistance, List<Vector3> output)
    {
        output.Clear();
        if (sampledPoints.Count < 2 || totalLength <= Mathf.Epsilon)
        {
            return;
        }

        var clampedStart = Mathf.Clamp(startDistance, 0f, totalLength);
        var clampedEnd = Mathf.Clamp(endDistance, 0f, totalLength);
        if (clampedEnd - clampedStart <= Mathf.Epsilon)
        {
            return;
        }

        AppendPointIfDistinct(output, EvaluatePointAtDistance(clampedStart));
        for (var i = 1; i < sampledPoints.Count - 1; i++)
        {
            var length = cumulativeLengths[i];
            if (length <= clampedStart || length >= clampedEnd)
            {
                continue;
            }

            AppendPointIfDistinct(output, sampledPoints[i]);
        }

        AppendPointIfDistinct(output, EvaluatePointAtDistance(clampedEnd));
    }

    private static void AppendPointIfDistinct(List<Vector3> points, Vector3 point)
    {
        if (points.Count > 0 && (points[points.Count - 1] - point).sqrMagnitude <= 0.000001f)
        {
            return;
        }

        points.Add(point);
    }

    private static Material GetOrCreateLineMaterial()
    {
        if (cachedLineMaterial == null)
        {
            cachedLineMaterial = CreateFallbackMaterial(
                "FuseBurnEffect_Line",
                "Universal Render Pipeline/Particles/Unlit",
                "Universal Render Pipeline/Unlit",
                "Sprites/Default");
        }

        ConfigureDoubleSided(cachedLineMaterial);
        return cachedLineMaterial;
    }

    private static Material GetOrCreateParticleMaterial()
    {
        if (cachedParticleMaterial == null)
        {
            cachedParticleMaterial = CreateFallbackMaterial(
                "FuseBurnEffect_Particles",
                "Universal Render Pipeline/Particles/Unlit",
                "Particles/Standard Unlit",
                "Sprites/Default");
        }

        ConfigureDoubleSided(cachedParticleMaterial);
        return cachedParticleMaterial;
    }

    private static Material CreateFallbackMaterial(string materialName, params string[] shaderNames)
    {
        for (var i = 0; i < shaderNames.Length; i++)
        {
            var shader = Shader.Find(shaderNames[i]);
            if (shader == null)
            {
                continue;
            }

            var material = new Material(shader)
            {
                name = materialName,
                hideFlags = HideFlags.HideAndDontSave
            };
            SetMaterialColorIfSupported(material, Color.white);
            return material;
        }

        return null;
    }

    private static void SetMaterialColorIfSupported(Material material, Color color)
    {
        if (material == null)
        {
            return;
        }

        if (material.HasProperty(BaseColorProperty))
        {
            material.SetColor(BaseColorProperty, color);
        }

        if (material.HasProperty(ColorProperty))
        {
            material.SetColor(ColorProperty, color);
        }
    }

    private static void ConfigureDoubleSided(Material material)
    {
        if (material != null && material.HasProperty(CullProperty))
        {
            material.SetFloat(CullProperty, (float)UnityEngine.Rendering.CullMode.Off);
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (controlPoints == null || controlPoints.Length == 0)
        {
            return;
        }

        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.85f);
        for (var i = 0; i < controlPoints.Length; i++)
        {
            var point = controlPoints[i];
            if (point == null)
            {
                continue;
            }

            Gizmos.DrawSphere(point.position, 0.07f);
            if (i == 0 || controlPoints[i - 1] == null)
            {
                continue;
            }

            Gizmos.DrawLine(controlPoints[i - 1].position, point.position);
        }
    }
}
