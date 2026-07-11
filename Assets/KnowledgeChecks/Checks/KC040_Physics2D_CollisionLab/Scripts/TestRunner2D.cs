using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class TestRunner2D : MonoBehaviour
{
    public enum ObjectShapeA
    {
        Circle,
        Square
    }

    [System.Serializable]
    public sealed class CollisionTestCase
    {
        public string testId;
        public string testName;
        public ObjectShapeA objectShapeA = ObjectShapeA.Circle;
        public float massA = 1f;
        public float massB = 1f;
        public float gravityScaleA;
        public float gravityScaleB;
        public Vector2 positionA = new(-4f, 0f);
        public Vector2 positionB = new(0f, 0f);
        public Vector2 velocityA = new(5f, 0f);
        public Vector2 velocityB = Vector2.zero;
        public float bounciness = 1f;
        public float friction;
        public bool freezeRotation = true;
        public CollisionDetectionMode2D collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        public bool wallEnabled;
        public Vector2 wallPosition = new(0f, 0f);
        public float wallRotationZ;
        public Vector2 wallScale = new(0.35f, 4f);
    }

    public static string ActiveTestId { get; private set; } = string.Empty;
    public static string ActiveTestName { get; private set; } = string.Empty;

    [Header("Scene References")]
    [SerializeField] private Rigidbody2D ballABody;
    [SerializeField] private CircleCollider2D ballACollider;
    [SerializeField] private CollisionProbe2D ballAProbe;
    [SerializeField] private PhysicsMaterial2D ballAMaterial;
    [SerializeField] private Rigidbody2D squareABody;
    [SerializeField] private BoxCollider2D squareACollider;
    [SerializeField] private CollisionProbe2D squareAProbe;
    [SerializeField] private PhysicsMaterial2D squareAMaterial;
    [SerializeField] private Rigidbody2D ballBBody;
    [SerializeField] private CircleCollider2D ballBCollider;
    [SerializeField] private CollisionProbe2D ballBProbe;
    [SerializeField] private PhysicsMaterial2D ballBMaterial;
    [SerializeField] private Transform wallTransform;
    [SerializeField] private BoxCollider2D wallCollider;
    [SerializeField] private PhysicsMaterial2D wallMaterial;

    [Header("Runner")]
    [SerializeField] private bool runOnStart;
    [SerializeField] private bool autoResetAfterCollision;
    [SerializeField, Min(0f)] private float launchDelaySeconds = 0.1f;
    [SerializeField, Min(0f)] private float autoResetDelaySeconds = 0.5f;
    [SerializeField, Min(0.1f)] private float completionTimeoutSeconds = 3f;
    [SerializeField] private int selectedTestIndex;
    [SerializeField] private CollisionTestCase[] testCases = new CollisionTestCase[0];

    private Coroutine currentRun;
    private bool awaitingCollision;
    private bool collisionHandled;
    private Rigidbody2D activeABody;
    private CollisionProbe2D activeAProbe;

    private void Awake()
    {
        ResolveReferences();
        EnsureTestCases();
        EnsureRuntimePanel();
    }

    private void OnEnable()
    {
        CollisionProbe2D.CollisionEntered += HandleProbeCollision;
    }

    private void OnDisable()
    {
        CollisionProbe2D.CollisionEntered -= HandleProbeCollision;
        awaitingCollision = false;
        collisionHandled = false;
        ActiveTestId = string.Empty;
        ActiveTestName = string.Empty;
    }

    private void Start()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        if (ShouldAutoRunOnStart())
        {
            StartSelectedTest();
            return;
        }

        ResetState();
    }

    private void OnValidate()
    {
        if (completionTimeoutSeconds < 0.1f)
        {
            completionTimeoutSeconds = 0.1f;
        }

        if (launchDelaySeconds < 0f)
        {
            launchDelaySeconds = 0f;
        }

        if (autoResetDelaySeconds < 0f)
        {
            autoResetDelaySeconds = 0f;
        }

        ClampSelectedIndex();
    }

    [ContextMenu("Load Default Test Cases")]
    public void LoadDefaultTestCases()
    {
        testCases = new[]
        {
            CreateCase("01", "球撞墙：水平撞竖直墙", 1f, 1f, new Vector2(-4f, 0f), new Vector2(20f, 20f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, true, Vector2.zero, 0f),
            CreateCase("02", "球撞墙：斜向撞竖直墙", 1f, 1f, new Vector2(-4f, -2f), new Vector2(20f, 20f), new Vector2(5f, 2f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, true, Vector2.zero, 0f),
            CreateCase("03", "球撞墙：撞 45 度斜面", 1f, 1f, new Vector2(-4f, 0f), new Vector2(20f, 20f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, true, new Vector2(0f, -0.5f), 45f),
            CreateCase("04", "等质量正碰：A 撞静止 B", 1f, 1f, new Vector2(-4f, 0f), new Vector2(0f, 0f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("05", "等质量对撞", 1f, 1f, new Vector2(-4f, 0f), new Vector2(4f, 0f), new Vector2(5f, 0f), new Vector2(-5f, 0f), 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("06", "等质量追尾", 1f, 1f, new Vector2(-4f, 0f), new Vector2(0f, 0f), new Vector2(8f, 0f), new Vector2(3f, 0f), 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("07", "轻球撞重球", 1f, 5f, new Vector2(-4f, 0f), new Vector2(0f, 0f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("08", "重球撞轻球", 5f, 1f, new Vector2(-4f, 0f), new Vector2(0f, 0f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("09", "斜向碰撞：无摩擦斜碰", 1f, 1f, new Vector2(-4f, 0.4f), new Vector2(0f, 0f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("10", "斜向碰撞：更明显擦边", 1f, 1f, new Vector2(-4f, 0.8f), new Vector2(0f, 0f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("11", "反弹系数：中等反弹", 1f, 1f, new Vector2(-4f, 0f), new Vector2(0f, 0f), new Vector2(5f, 0f), Vector2.zero, 0.5f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("12", "高速碰撞", 1f, 1f, new Vector2(-6f, 0f), new Vector2(0f, 0f), new Vector2(80f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("13", "极高速碰撞", 1f, 1f, new Vector2(-6f, 0f), new Vector2(0f, 0f), new Vector2(150f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, false, Vector2.zero, 0f),
            CreateCase("14", "球撞地面：45 度向右下撞水平地面（带重力）", 1f, 1f, new Vector2(-4f, 2f), new Vector2(20f, 20f), new Vector2(5f, -5f), Vector2.zero, 0f, 0.2f, true, CollisionDetectionMode2D.Continuous, true, new Vector2(0f, -2.5f), 90f, 1f, 0f, new Vector2(0.35f, 6f)),
            CreateCase("15", "球撞墙角：水平撞矩形顶点", 1f, 1f, new Vector2(-4f, 2.3f), new Vector2(20f, 20f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, true, CollisionDetectionMode2D.Continuous, true, Vector2.zero, 0f, 0f, 0f, new Vector2(0.35f, 4f)),
            CreateCase("16", "方形物体撞墙角", 1f, 1f, new Vector2(-4f, 2.5f), new Vector2(20f, 20f), new Vector2(5f, 0f), Vector2.zero, 1f, 0f, false, CollisionDetectionMode2D.Continuous, true, Vector2.zero, 0f, 0f, 0f, new Vector2(0.35f, 4f), ObjectShapeA.Square),
        };

        selectedTestIndex = 0;
    }

    public int GetTestCaseCount()
    {
        EnsureTestCases();
        return testCases?.Length ?? 0;
    }

    public int GetSelectedTestIndex()
    {
        EnsureTestCases();
        return selectedTestIndex;
    }

    public string GetTestCaseName(int index)
    {
        EnsureTestCases();
        if (testCases == null || index < 0 || index >= testCases.Length)
        {
            return string.Empty;
        }

        return testCases[index].testName ?? string.Empty;
    }

    public void SetSelectedTestIndex(int index)
    {
        EnsureTestCases();
        if (testCases == null || testCases.Length == 0)
        {
            selectedTestIndex = 0;
            return;
        }

        selectedTestIndex = Mathf.Clamp(index, 0, testCases.Length - 1);
    }

    [ContextMenu("Apply Selected Test")]
    public void ApplySelectedTestCase()
    {
        ResolveReferences();
        EnsureTestCases();

        var testCase = GetSelectedTestCase();
        if (testCase == null)
        {
            return;
        }

        ApplyTestCase(testCase, false);
    }

    [ContextMenu("Reset State")]
    public void ResetState()
    {
        if (currentRun != null)
        {
            StopCoroutine(currentRun);
            currentRun = null;
        }

        ResolveReferences();
        EnsureTestCases();

        var testCase = GetSelectedTestCase();
        if (testCase == null)
        {
            return;
        }

        ApplyTestCase(testCase, true);
        awaitingCollision = false;
        collisionHandled = false;
        ActiveTestId = string.Empty;
        ActiveTestName = string.Empty;
    }

    public void RestartSelectedTest()
    {
        ResetState();
        StartSelectedTest();
    }

    [ContextMenu("Run Selected Test")]
    public void StartSelectedTest()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[TestRunner2D] Run Selected Test requires Play Mode.", this);
            return;
        }

        if (currentRun != null)
        {
            StopCoroutine(currentRun);
        }

        ResolveReferences();
        EnsureTestCases();

        var testCase = GetSelectedTestCase();
        if (testCase == null)
        {
            return;
        }

        currentRun = StartCoroutine(RunTestCaseCoroutine(testCase));
    }

    private IEnumerator RunTestCaseCoroutine(CollisionTestCase testCase)
    {
        ApplyTestCase(testCase, true);
        yield return new WaitForFixedUpdate();

        ActiveTestId = testCase.testId;
        ActiveTestName = testCase.testName;
        awaitingCollision = true;
        collisionHandled = false;

        Debug.Log(
            $"[TestRunner2D] Start testId={testCase.testId} testName={testCase.testName}\n" +
            $"Fixed Timestep: {Time.fixedDeltaTime}\n" +
            $"Collision Detection: {testCase.collisionDetectionMode}\n" +
            $"Object_A shape={testCase.objectShapeA} mass={testCase.massA} gravityScale={testCase.gravityScaleA} position={testCase.positionA} velocity={testCase.velocityA}\n" +
            $"Ball_B mass={testCase.massB} gravityScale={testCase.gravityScaleB} position={testCase.positionB} velocity={testCase.velocityB}\n" +
            $"Bounciness={testCase.bounciness} Friction={testCase.friction} FreezeRotation={testCase.freezeRotation}\n" +
            $"Wall Enabled={testCase.wallEnabled} Wall Position={testCase.wallPosition} Wall RotationZ={testCase.wallRotationZ}",
            this);

        if (launchDelaySeconds > 0f)
        {
            yield return new WaitForSeconds(launchDelaySeconds);
        }

        if (activeABody != null)
        {
            activeABody.linearVelocity = testCase.velocityA;
        }

        ballBBody.linearVelocity = testCase.velocityB;

        var elapsed = 0f;
        while (!collisionHandled && elapsed < completionTimeoutSeconds)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (!collisionHandled)
        {
            Debug.LogWarning(
                $"[TestRunner2D] Timeout testId={testCase.testId} testName={testCase.testName} elapsed={elapsed:F2}s",
                this);
            awaitingCollision = false;
        }

        currentRun = null;
    }

    private void HandleProbeCollision(CollisionProbe2D probe, Collision2D collision)
    {
        if (!awaitingCollision || collisionHandled)
        {
            return;
        }

        if (probe != activeAProbe && probe != ballBProbe)
        {
            return;
        }

        collisionHandled = true;
        awaitingCollision = false;

        Debug.Log(
            $"[TestRunner2D] Completed testId={ActiveTestId} testName={ActiveTestName}\n" +
            $"Object_A current velocity={(activeABody != null ? activeABody.linearVelocity.ToString() : "No Rigidbody2D")} angularVelocity={(activeABody != null ? activeABody.angularVelocity.ToString() : "No Rigidbody2D")}\n" +
            $"Ball_B current velocity={ballBBody.linearVelocity} angularVelocity={ballBBody.angularVelocity}",
            this);

        if (Application.isPlaying && autoResetAfterCollision)
        {
            StartCoroutine(AutoResetCoroutine());
        }
    }

    private IEnumerator AutoResetCoroutine()
    {
        yield return new WaitForSeconds(autoResetDelaySeconds);
        ResetState();
    }

    private void ApplyTestCase(CollisionTestCase testCase, bool zeroVelocities)
    {
        SetActiveShapeA(testCase.objectShapeA);
        ConfigureBody(activeABody, GetActiveACollider(), GetActiveAMaterial(), testCase.massA, testCase.gravityScaleA, testCase.bounciness, testCase.friction, testCase.freezeRotation, testCase.collisionDetectionMode);
        ConfigureBody(ballBBody, ballBCollider, ballBMaterial, testCase.massB, testCase.gravityScaleB, testCase.bounciness, testCase.friction, testCase.freezeRotation, testCase.collisionDetectionMode);
        ConfigureWall(testCase);

        ResetBody(activeABody, testCase.positionA, zeroVelocities ? Vector2.zero : testCase.velocityA);
        ResetBody(ballBBody, testCase.positionB, zeroVelocities ? Vector2.zero : testCase.velocityB);

        Physics2D.SyncTransforms();
    }

    private void ConfigureBody(
        Rigidbody2D body,
        Collider2D collider,
        PhysicsMaterial2D material,
        float mass,
        float gravityScale,
        float bounciness,
        float friction,
        bool freezeRotation,
        CollisionDetectionMode2D collisionDetectionMode)
    {
        if (body == null || collider == null)
        {
            return;
        }

        if (material != null)
        {
            material.bounciness = bounciness;
            material.friction = friction;
            collider.sharedMaterial = material;
        }

        body.bodyType = RigidbodyType2D.Dynamic;
        body.gravityScale = gravityScale;
        body.linearDamping = 0f;
        body.angularDamping = 0f;
        body.interpolation = RigidbodyInterpolation2D.None;
        body.collisionDetectionMode = collisionDetectionMode;
        body.constraints = freezeRotation ? RigidbodyConstraints2D.FreezeRotation : RigidbodyConstraints2D.None;
        body.mass = Mathf.Max(0.0001f, mass);
        body.simulated = true;
        body.Sleep();
    }

    private void ConfigureWall(CollisionTestCase testCase)
    {
        if (wallTransform == null)
        {
            return;
        }

        wallTransform.gameObject.SetActive(testCase.wallEnabled);
        if (!testCase.wallEnabled)
        {
            return;
        }

        wallTransform.position = new Vector3(testCase.wallPosition.x, testCase.wallPosition.y, 0f);
        wallTransform.rotation = Quaternion.Euler(0f, 0f, testCase.wallRotationZ);
        wallTransform.localScale = new Vector3(testCase.wallScale.x, testCase.wallScale.y, 1f);

        if (wallCollider != null && wallMaterial != null)
        {
            wallMaterial.bounciness = testCase.bounciness;
            wallMaterial.friction = testCase.friction;
            wallCollider.sharedMaterial = wallMaterial;
        }
    }

    private static void ResetBody(Rigidbody2D body, Vector2 position, Vector2 velocity)
    {
        if (body == null)
        {
            return;
        }

        body.position = position;
        body.rotation = 0f;
        body.linearVelocity = velocity;
        body.angularVelocity = 0f;
        body.transform.position = new Vector3(position.x, position.y, body.transform.position.z);
        body.transform.rotation = Quaternion.identity;
    }

    private void ResolveReferences()
    {
        if (ballABody == null)
        {
            var ballA = GameObject.Find("Ball_A");
            ballABody = ballA != null ? ballA.GetComponent<Rigidbody2D>() : null;
        }

        if (ballACollider == null && ballABody != null)
        {
            ballACollider = ballABody.GetComponent<CircleCollider2D>();
        }

        if (ballAProbe == null && ballABody != null)
        {
            ballAProbe = ballABody.GetComponent<CollisionProbe2D>();
        }

        if (ballAMaterial == null && ballACollider != null)
        {
            ballAMaterial = ballACollider.sharedMaterial;
        }

        if (squareABody == null)
        {
            var squareA = GameObject.Find("Square_A");
            squareABody = squareA != null ? squareA.GetComponent<Rigidbody2D>() : null;
        }

        if (squareACollider == null && squareABody != null)
        {
            squareACollider = squareABody.GetComponent<BoxCollider2D>();
        }

        if (squareAProbe == null && squareABody != null)
        {
            squareAProbe = squareABody.GetComponent<CollisionProbe2D>();
        }

        if (squareAMaterial == null && squareACollider != null)
        {
            squareAMaterial = squareACollider.sharedMaterial;
        }

        if (ballBBody == null)
        {
            var ballB = GameObject.Find("Ball_B");
            ballBBody = ballB != null ? ballB.GetComponent<Rigidbody2D>() : null;
        }

        if (ballBCollider == null && ballBBody != null)
        {
            ballBCollider = ballBBody.GetComponent<CircleCollider2D>();
        }

        if (ballBProbe == null && ballBBody != null)
        {
            ballBProbe = ballBBody.GetComponent<CollisionProbe2D>();
        }

        if (ballBMaterial == null && ballBCollider != null)
        {
            ballBMaterial = ballBCollider.sharedMaterial;
        }

        if (wallTransform == null)
        {
            var wall = GameObject.Find("Wall");
            wallTransform = wall != null ? wall.transform : null;
        }

        if (wallCollider == null && wallTransform != null)
        {
            wallCollider = wallTransform.GetComponent<BoxCollider2D>();
        }

        if (wallMaterial == null && wallCollider != null)
        {
            wallMaterial = wallCollider.sharedMaterial;
        }
    }

    private void EnsureRuntimePanel()
    {
        if (GetComponent<KC040RuntimeTestCasePanel>() == null)
        {
            gameObject.AddComponent<KC040RuntimeTestCasePanel>();
        }
    }

    private void EnsureTestCases()
    {
        if (testCases == null || testCases.Length == 0)
        {
            LoadDefaultTestCases();
        }

        ClampSelectedIndex();
    }

    private CollisionTestCase GetSelectedTestCase()
    {
        if (testCases == null || testCases.Length == 0)
        {
            return null;
        }

        ClampSelectedIndex();
        return testCases[selectedTestIndex];
    }

    private void ClampSelectedIndex()
    {
        if (testCases == null || testCases.Length == 0)
        {
            selectedTestIndex = 0;
            return;
        }

        selectedTestIndex = Mathf.Clamp(selectedTestIndex, 0, testCases.Length - 1);
    }

    private bool ShouldAutoRunOnStart()
    {
        return runOnStart && GetComponent<KC040RuntimeTestCasePanel>() == null;
    }

    private static CollisionTestCase CreateCase(
        string testId,
        string testName,
        float massA,
        float massB,
        Vector2 positionA,
        Vector2 positionB,
        Vector2 velocityA,
        Vector2 velocityB,
        float bounciness,
        float friction,
        bool freezeRotation,
        CollisionDetectionMode2D collisionDetectionMode,
        bool wallEnabled,
        Vector2 wallPosition,
        float wallRotationZ,
        float gravityScaleA = 0f,
        float gravityScaleB = 0f,
        Vector2 wallScale = default,
        ObjectShapeA objectShapeA = ObjectShapeA.Circle)
    {
        if (wallScale == default)
        {
            wallScale = new Vector2(0.35f, 4f);
        }

        return new CollisionTestCase
        {
            testId = testId,
            testName = testName,
            objectShapeA = objectShapeA,
            massA = massA,
            massB = massB,
            gravityScaleA = gravityScaleA,
            gravityScaleB = gravityScaleB,
            positionA = positionA,
            positionB = positionB,
            velocityA = velocityA,
            velocityB = velocityB,
            bounciness = bounciness,
            friction = friction,
            freezeRotation = freezeRotation,
            collisionDetectionMode = collisionDetectionMode,
            wallEnabled = wallEnabled,
            wallPosition = wallPosition,
            wallRotationZ = wallRotationZ,
            wallScale = wallScale
        };
    }

    private void SetActiveShapeA(ObjectShapeA objectShapeA)
    {
        var useSquare = objectShapeA == ObjectShapeA.Square && squareABody != null && squareACollider != null;
        SetObjectActive(ballABody, !useSquare);
        SetObjectActive(squareABody, useSquare);

        activeABody = useSquare ? squareABody : ballABody;
        activeAProbe = useSquare ? squareAProbe : ballAProbe;
    }

    private Collider2D GetActiveACollider()
    {
        return activeABody == squareABody ? squareACollider : ballACollider;
    }

    private PhysicsMaterial2D GetActiveAMaterial()
    {
        return activeABody == squareABody ? squareAMaterial : ballAMaterial;
    }

    private static void SetObjectActive(Rigidbody2D body, bool active)
    {
        if (body != null && body.gameObject.activeSelf != active)
        {
            body.gameObject.SetActive(active);
        }
    }
}
