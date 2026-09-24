using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// KC065 driver. Compares "editor 60 FPS" against "editor uncapped (~250 FPS)" with everything else
/// held fixed, and reports the quantities that the naked eye cannot separate:
///
/// 1. per real second horizontal travel, recorded twice — the physics pose (`Rigidbody2D.position`)
///    and the rendered pose (`Transform.position` read in `RenderPipelineManager.beginCameraRendering`);
/// 2. jump apex above the take-off point, again for both poses, plus the real time to reach it;
/// 3. the horizontal velocity samples, so "the speed number looks the same" can be confirmed;
/// 4. physics step rate and game-time/real-time ratio, which separate "time is being clipped" from
///    "the render pose lags the physics pose".
///
/// Input is injected at the same point in the frame where the real input result would appear
/// (`PlayerController.horizontalInput` / `jumpQueued` written right after `Update`), so both
/// conditions receive byte-identical input. Manual mode (`M`) disables injection so the scene can
/// also be judged by hand; manual rounds are marked as such and are not used for the verdict.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class KC065FrameRateKinematicsProbe : MonoBehaviour
{
    private const string CsvFileName = "KC065_frame_samples.csv";
    private const string RoundCsvFileName = "KC065_round_results.csv";

    [SerializeField] private PlayerController player;
    [SerializeField] private Rigidbody2D playerBody;
    [SerializeField] private Camera targetCamera;

    private readonly List<FrameSample> samples = new List<FrameSample>();
    private readonly List<RoundResult> results = new List<RoundResult>();
    private readonly List<StepSample> stepSamples = new List<StepSample>();
    private readonly StringBuilder csv = new StringBuilder(8192);

    private FieldInfo horizontalInputField;
    private FieldInfo jumpQueuedField;

    private bool isRunning;
    private bool manualInput;
    private bool injectHorizontal;
    private bool injectJumpOnce;
    private bool renderHookInstalled;

    // E2: bypass the controller and drive the rigidbody from here, one write per fixed step.
    private bool velocityOverrideActive;
    private float velocityOverrideSpeed;
    private bool playerWasEnabled;

    // E1: per-fixed-step trace (this component runs after PlayerController, see the attribute).
    private bool stepTraceActive;

    private string lastReport = "(none)";

    // E6: a reference body with the same velocity written every step but with interpolation off.
    private Rigidbody2D referenceBody;
    private Collider2D referenceCollider;
    private bool referenceDriveActive;
    private const float ReferenceDriveSpeed = 3.4f;

    // E13: reproduce the controller's redundant per-step lifecycle writes on the reference body.
    private bool referenceRewriteSimulated;
    private bool referenceRewriteColliderEnabled;

    /// <summary>E10: switch the reference body's interpolation so the renderer/interpolation
    /// combination can be tested without the controller.</summary>
    public void SetReferenceInterpolation(bool interpolate)
    {
        EnsureReferenceBody();
        if (referenceBody != null)
        {
            referenceBody.interpolation = interpolate
                ? RigidbodyInterpolation2D.Interpolate
                : RigidbodyInterpolation2D.None;
        }
    }

    /// <summary>E13: make the reference body mirror PlayerController.SynchronizeLifecycleDerivedState,
    /// which writes `body.simulated` and `collider.enabled` on every fixed step even when unchanged.</summary>
    public void SetReferenceRedundantWrites(bool rewriteSimulated, bool rewriteColliderEnabled)
    {
        EnsureReferenceBody();
        referenceRewriteSimulated = rewriteSimulated;
        referenceRewriteColliderEnabled = rewriteColliderEnabled;
    }

    // The HUD must not become part of the measurement: rebuilding the summary every OnGUI pass cost
    // enough to hold the "uncapped" condition near 60-65 FPS (and unequally between conditions,
    // because the second one carries more rows). Both strings are therefore cached and refreshed at
    // a fixed low rate.
    private string cachedSummary = "(no results yet)";
    private string cachedLiveLine = string.Empty;
    private float hudRefreshAt;

    private string status = "idle - press 1 (60fps), 2 (uncapped) or M (manual)";
    private string activeKind = string.Empty;
    private int activeCondition;
    private int activeRound;
    private int fixedStepsInPhase;
    private bool phaseActive;

    private float renderX;
    private float renderY;
    private float measuredFps;
    private int fpsFrames;
    private float fpsWindowStart;

    public bool IsRunning => isRunning;
    public bool IsManualInput => manualInput;
    public string Status => status;
    public string LastReport => lastReport;

    /// <summary>E1 + E5 + E6 in one pass: trace the controller's decisions and compare with a
    /// non-interpolated reference body that is driven with the same velocity.</summary>
    public void RunDiagnosis(int targetFrameRate, float seconds)
    {
        if (!isRunning)
        {
            StartCoroutine(DiagnosisRoutine(targetFrameRate, seconds));
        }
    }

    /// <summary>E11: bisect the player's components - disable one at a time (controller and
    /// interpolation stay on) and see which removal restores full travel speed.</summary>
    public void RunComponentBisect(int targetFrameRate, float seconds)
    {
        if (!isRunning)
        {
            StartCoroutine(ComponentBisectRoutine(targetFrameRate, seconds));
        }
    }

    /// <summary>E12: keep the controller running and re-write the same velocity from the probe
    /// (execution order +1000, i.e. after the controller) to separate "who writes / when" from
    /// "the controller's other per-step work".</summary>
    public void RunPostWriteTest(int targetFrameRate, float seconds)
    {
        if (!isRunning)
        {
            StartCoroutine(PostWriteRoutine(targetFrameRate, seconds));
        }
    }

    private IEnumerator PostWriteRoutine(int targetFrameRate, float seconds)
    {
        isRunning = true;
        status = "E12 post-write @ " + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate);
        yield return WaitUnscaledSeconds(KC065FrameRateKinematicsLayout.SettleSeconds);

        var report = new StringBuilder();

        // 变体 A：控制器照常按输入写速度，探针在它之后再写同样的 3.4
        injectHorizontal = !manualInput;
        velocityOverrideSpeed = 3.4f;
        velocityOverrideActive = true;
        yield return MeasureTravelForBisect(targetFrameRate, seconds, injectInput: true);
        velocityOverrideActive = false;
        injectHorizontal = false;
        report.AppendLine(string.Format("A 控制器写(含输入) + 探针再写3.4: {0:F3} 位移/秒", travelResult));

        // 变体 B：不给输入（控制器写减速度），探针在它之后写 3.4
        velocityOverrideSpeed = 3.4f;
        velocityOverrideActive = true;
        yield return MeasureTravelForBisect(targetFrameRate, seconds, injectInput: false);
        velocityOverrideActive = false;
        report.AppendLine(string.Format("B 控制器写(无输入) + 探针再写3.4: {0:F3} 位移/秒", travelResult));

        // 变体 C：控制器禁用、探针单独写 3.4（E2 的等价复核）
        player.enabled = false;
        velocityOverrideActive = true;
        yield return MeasureTravelForBisect(targetFrameRate, seconds, injectInput: false);
        velocityOverrideActive = false;
        player.enabled = true;
        report.AppendLine(string.Format("C 仅探针写3.4（控制器关闭）: {0:F3} 位移/秒", travelResult));

        lastReport = report.ToString().TrimEnd();
        Debug.Log("[KC065] E12 post-write\n" + lastReport);
        Application.targetFrameRate = -1;
        status = "E12 done";
        isRunning = false;
    }

    private float travelResult;

    private IEnumerator MeasureTravelForBisect(int targetFrameRate, float seconds, bool injectInput)
    {
        Application.targetFrameRate = targetFrameRate;
        ResetPlayerToStart();
        yield return WaitUntilSettled();

        var startX = playerBody.position.x;
        var startReal = Time.unscaledTime;
        injectHorizontal = injectInput && !manualInput;
        yield return WaitUnscaledSeconds(seconds);
        injectHorizontal = false;

        var realSeconds = Time.unscaledTime - startReal;
        travelResult = realSeconds > 0f ? (playerBody.position.x - startX) / realSeconds : 0f;
    }

    private IEnumerator ComponentBisectRoutine(int targetFrameRate, float seconds)
    {
        isRunning = true;
        var report = new StringBuilder();
        status = "E11 component bisect @ " + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate);
        yield return WaitUnscaledSeconds(KC065FrameRateKinematicsLayout.SettleSeconds);

        var candidates = new List<MonoBehaviour>();
        foreach (var behaviour in player.GetComponents<MonoBehaviour>())
        {
            if (behaviour == null || behaviour == this || behaviour is PlayerController ||
                behaviour is KC065StepTraceBeforeProbe)
            {
                continue;
            }

            candidates.Add(behaviour);
        }

        var interpolation = playerBody.interpolation;

        yield return MeasureTravelForBisect(targetFrameRate, seconds, injectInput: true);
        report.AppendLine(string.Format("基线（全部启用）: {0:F3} 位移/秒", travelResult));

        playerBody.interpolation = RigidbodyInterpolation2D.None;
        yield return MeasureTravelForBisect(targetFrameRate, seconds, injectInput: true);
        report.AppendLine(string.Format("插值=None: {0:F3} 位移/秒", travelResult));
        playerBody.interpolation = interpolation;

        player.enabled = false;
        yield return MeasureTravelForBisect(targetFrameRate, seconds, injectInput: true);
        report.AppendLine(string.Format("禁用 PlayerController: {0:F3} 位移/秒", travelResult));
        player.enabled = true;

        foreach (var behaviour in candidates)
        {
            behaviour.enabled = false;
            yield return MeasureTravelForBisect(targetFrameRate, seconds, injectInput: true);
            var value = travelResult;
            behaviour.enabled = true;
            report.AppendLine(string.Format("禁用 {0}: {1:F3} 位移/秒", behaviour.GetType().Name, value));
        }

        lastReport = report.ToString().TrimEnd();
        Debug.Log("[KC065] E11 bisect\n" + lastReport);
        Application.targetFrameRate = -1;
        status = "E11 done";
        isRunning = false;
    }

    public void Configure(PlayerController controller, Rigidbody2D body, Camera sceneCamera)
    {
        player = controller;
        playerBody = body;
        targetCamera = sceneCamera;
        CacheInputFields();
    }

    public string GetSummary()
    {
        if (results.Count == 0)
        {
            return "(no results yet)";
        }

        var summary = new StringBuilder();
        AppendConditionSummary(summary, 60);
        AppendConditionSummary(summary, -1);
        return summary.ToString();
    }

    public void ClearResults()
    {
        samples.Clear();
        results.Clear();
        status = "cleared - press 1 (60fps), 2 (uncapped) or M (manual)";
        Debug.Log("[KC065] results cleared.");
    }

    public void RunAll()
    {
        if (!isRunning)
        {
            StartCoroutine(RunAllRoutine());
        }
    }

    public void RunSingle(int targetFrameRate)
    {
        if (!isRunning)
        {
            StartCoroutine(RunSingleRoutine(targetFrameRate));
        }
    }

    /// <summary>
    /// E2: disable the controller and drive the body from here every fixed step, so "physics plus
    /// timestep" can be measured without the controller's per-step decisions.
    /// </summary>
    public void RunVelocityOverrideTest(int targetFrameRate, float seconds)
    {
        if (!isRunning)
        {
            StartCoroutine(VelocityOverrideRoutine(targetFrameRate, seconds));
        }
    }

    /// <summary>E1: keep the normal input path, but record one row per fixed step.</summary>
    public void RunStepTrace(int targetFrameRate, float seconds)
    {
        if (!isRunning)
        {
            StartCoroutine(StepTraceRoutine(targetFrameRate, seconds));
        }
    }

    private void Awake()
    {
        CacheInputFields();
    }

    private void OnEnable()
    {
        if (!renderHookInstalled)
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            renderHookInstalled = true;
        }
    }

    private void OnDisable()
    {
        if (renderHookInstalled)
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            renderHookInstalled = false;
        }

        injectHorizontal = false;
        injectJumpOnce = false;
    }

    private void Update()
    {
        CountFps();
        HandleShortcuts();
    }

    private void FixedUpdate()
    {
        if (phaseActive)
        {
            fixedStepsInPhase++;
        }

        if (playerBody == null)
        {
            return;
        }

        if (velocityOverrideActive)
        {
            var velocity = playerBody.linearVelocity;
            velocity.x = velocityOverrideSpeed;
            playerBody.linearVelocity = velocity;
        }

        if (stepTraceActive)
        {
            var position = playerBody.position;
            var velocityNow = playerBody.linearVelocity;
            var referenceX = referenceBody != null ? referenceBody.position.x : 0f;
            if (referenceDriveActive && referenceBody != null)
            {
                referenceBody.linearVelocity = new Vector2(ReferenceDriveSpeed, 0f);

                // Mirror PlayerController.SynchronizeLifecycleDerivedState.
                if (referenceRewriteSimulated)
                {
                    referenceBody.simulated = true;
                }

                if (referenceRewriteColliderEnabled && referenceCollider != null)
                {
                    referenceCollider.enabled = true;
                }
            }

            stepSamples.Add(new StepSample
            {
                Step = stepSamples.Count,
                FixedTime = Time.fixedTime,
                RealTime = Time.unscaledTime,
                X = position.x,
                Y = position.y,
                VelocityX = velocityNow.x,
                VelocityY = velocityNow.y,
                HorizontalInput = ReadPrivateFloat("horizontalInput"),
                JumpQueued = ReadPrivateBool("jumpQueued"),
                GravityScale = playerBody.gravityScale,
                Grounded = player != null && player.IsGrounded,
                PlayerDrivenSpeed = player != null ? player.PlayerDrivenHorizontalSpeed : 0f,
                AnimationSpeed = player != null ? player.AnimationHorizontalSpeed : 0f,
                HasBottomContact = player != null && player.LastHasBottomGroundContact,
                BelowFeet = player == null || !player.LastIsContactAtOrBelowFeet.HasValue
                    ? -1
                    : player.LastIsContactAtOrBelowFeet.Value ? 1 : 0,
                StepTraversalCount = ReadPrivateInt("groundStepTraversalCount"),
                AirborneDescent = ReadPrivateBool("hasObservedAirborneDescent"),
                ReferenceX = referenceX
            });
        }
    }

    private void HandleShortcuts()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || isRunning)
        {
            return;
        }

        if (keyboard.digit1Key.wasPressedThisFrame)
        {
            RunSingle(60);
        }
        else if (keyboard.digit2Key.wasPressedThisFrame)
        {
            RunSingle(-1);
        }
        else if (keyboard.digit0Key.wasPressedThisFrame)
        {
            ClearResults();
        }
        else if (keyboard.mKey.wasPressedThisFrame)
        {
            manualInput = !manualInput;
            status = manualInput
                ? "manual input ON - drive with the real keys; automated rounds will be marked manual"
                : "manual input OFF - automated injection active";
            Debug.Log("[KC065] " + status);
        }
    }

    private void CountFps()
    {
        fpsFrames++;
        var now = Time.unscaledTime;
        if (fpsWindowStart <= 0f)
        {
            fpsWindowStart = now;
            return;
        }

        var elapsed = now - fpsWindowStart;
        if (elapsed < 1f)
        {
            return;
        }

        measuredFps = fpsFrames / elapsed;
        fpsFrames = 0;
        fpsWindowStart = now;
    }

    private IEnumerator RunAllRoutine()
    {
        isRunning = true;
        samples.Clear();
        results.Clear();

        foreach (var targetFrameRate in KC065FrameRateKinematicsLayout.ConditionFrameRates)
        {
            yield return RunConditionRoutine(targetFrameRate);
        }

        Application.targetFrameRate = -1;
        WriteCsv();
        WriteRoundCsv();
        Debug.Log("[KC065] " + BuildSummaryLog());
        status = "done - summary below (see also " + CsvPath() + ")";
        isRunning = false;
    }

    private IEnumerator RunSingleRoutine(int targetFrameRate)
    {
        isRunning = true;
        yield return RunConditionRoutine(targetFrameRate);
        Application.targetFrameRate = -1;
        WriteCsv();
        WriteRoundCsv();
        Debug.Log("[KC065] " + BuildSummaryLog());
        status = "done - summary below";
        isRunning = false;
    }

    private IEnumerator RunConditionRoutine(int targetFrameRate)
    {
        Application.targetFrameRate = targetFrameRate;
        status = "settling at " + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate);
        yield return WaitUnscaledSeconds(KC065FrameRateKinematicsLayout.SettleSeconds);

        for (var round = 0; round < KC065FrameRateKinematicsLayout.RoundCount; round++)
        {
            yield return RunTravelRound(targetFrameRate, round);
            yield return RunJumpRound(targetFrameRate, round);
        }
    }

    private IEnumerator RunTravelRound(int targetFrameRate, int round)
    {
        ResetPlayerToStart();
        yield return WaitUntilSettled();

        BeginPhase("travel", targetFrameRate, round);
        injectHorizontal = !manualInput;
        yield return WaitUnscaledSeconds(KC065FrameRateKinematicsLayout.RunSeconds);
        injectHorizontal = false;
        EndPhase();
    }

    private IEnumerator RunJumpRound(int targetFrameRate, int round)
    {
        ResetPlayerToStart();
        yield return WaitUntilSettled();

        BeginPhase("jump", targetFrameRate, round);
        if (!manualInput)
        {
            injectJumpOnce = true;
        }

        var deadline = Time.unscaledTime + KC065FrameRateKinematicsLayout.MaxJumpSeconds;
        var hasLeftGround = false;
        while (Time.unscaledTime < deadline)
        {
            yield return null;

            // The jump request is consumed by the next FixedUpdate, so the phase must not treat the
            // still-grounded frames before take-off as "already landed".
            if (!hasLeftGround)
            {
                hasLeftGround = !player.IsGrounded || playerBody.linearVelocity.y > 0.5f;
                continue;
            }

            if (CurrentPhaseSampleCount() > 8 && player != null && player.IsGrounded && playerBody.linearVelocity.y <= 0.05f)
            {
                break;
            }
        }

        EndPhase();
    }

    private void BeginPhase(string kind, int targetFrameRate, int round)
    {
        activeKind = kind;
        activeCondition = targetFrameRate;
        activeRound = round;
        fixedStepsInPhase = 0;
        phaseStartSampleIndex = samples.Count;
        phaseActive = true;
        injectJumpOnce = false;
        status = string.Format(
            "{0} @ {1} round {2}/{3}",
            kind,
            KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate),
            round + 1,
            KC065FrameRateKinematicsLayout.RoundCount);
    }

    private void EndPhase()
    {
        phaseActive = false;
        injectHorizontal = false;
        injectJumpOnce = false;

        var first = phaseStartSampleIndex;
        var last = samples.Count - 1;
        if (last <= first)
        {
            return;
        }

        var result = new RoundResult
        {
            Kind = activeKind,
            TargetFrameRate = activeCondition,
            Round = activeRound,
            Manual = manualInput,
            EditorFocused = Application.isFocused,
            MeasuredFps = measuredFps,
            RealSeconds = samples[last].RealTime - samples[first].RealTime,
            GameSeconds = samples[last].GameTime - samples[first].GameTime,
            PhysicsDeltaX = samples[last].PhysicsX - samples[first].PhysicsX,
            RenderDeltaX = samples[last].RenderX - samples[first].RenderX,
            FixedSteps = fixedStepsInPhase,
            FixedDeltaTime = Time.fixedDeltaTime,
            VSyncCount = QualitySettings.vSyncCount,
            VelocityMean = MeanVelocity(first, last),
            VelocityMin = MinVelocity(first, last),
            VelocityMax = MaxVelocity(first, last)
        };

        if (activeKind == "jump")
        {
            result.PhysicsApex = ApexOffset(first, last, useRender: false);
            result.RenderApex = ApexOffset(first, last, useRender: true);
            result.SecondsToPhysicsApex = SecondsToApex(first, last);
            result.ConfiguredJumpVelocity = ReadPrivateFloat("jumpVelocity");
            result.ObservedTakeoffVelocityY = MaxVelocityY(first, last);
            result.ObservedGravityScale = MaxGravityScale(first, last);
        }

        results.Add(result);
        cachedSummary = GetSummary();
    }

    private int phaseStartSampleIndex;

    private void ResetPlayerToStart()
    {
        if (playerBody == null)
        {
            return;
        }

        var start = KC065FrameRateKinematicsLayout.PlayerStart;
        playerBody.position = start;
        playerBody.transform.position = new Vector3(start.x, start.y, 0f);
        playerBody.linearVelocity = Vector2.zero;
        playerBody.angularVelocity = 0f;
        Physics2D.SyncTransforms();
    }

    private IEnumerator WaitUntilSettled()
    {
        var deadline = Time.unscaledTime + 3f;
        while (Time.unscaledTime < deadline)
        {
            yield return null;
            if (player != null && player.IsGrounded && Mathf.Abs(playerBody.linearVelocity.y) < 0.05f)
            {
                yield return null;
                yield break;
            }
        }
    }

    private IEnumerator WaitUnscaledSeconds(float seconds)
    {
        var deadline = Time.unscaledTime + seconds;
        while (Time.unscaledTime < deadline)
        {
            yield return null;
        }
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera != targetCamera)
        {
            return;
        }

        // Cached lazily: a domain reload (e.g. a script change while playing) recreates this
        // component and clears instance fields, and a null cache silently disables injection.
        CacheInputFields();

        if (injectHorizontal && !manualInput && horizontalInputField != null)
        {
            horizontalInputField.SetValue(player, 1f);
        }

        if (injectJumpOnce && !manualInput && jumpQueuedField != null)
        {
            jumpQueuedField.SetValue(player, true);
            injectJumpOnce = false;
        }

        if (!phaseActive || playerBody == null)
        {
            return;
        }

        samples.Add(new FrameSample
        {
            Condition = activeCondition,
            Kind = activeKind,
            Round = activeRound,
            Frame = Time.frameCount,
            RealTime = Time.unscaledTime,
            GameTime = Time.time,
            FixedTime = Time.fixedTime,
            PhysicsX = playerBody.position.x,
            PhysicsY = playerBody.position.y,
            RenderX = player.transform.position.x,
            RenderY = player.transform.position.y,
            VelocityX = playerBody.linearVelocity.x,
            VelocityY = playerBody.linearVelocity.y,
            GravityScale = playerBody.gravityScale,
            Grounded = player != null && player.IsGrounded,
            Manual = manualInput
        });
    }

    private int CurrentPhaseSampleCount()
    {
        return samples.Count - phaseStartSampleIndex;
    }

    private void CacheInputFields()
    {
        if (horizontalInputField != null && jumpQueuedField != null)
        {
            return;
        }

        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        horizontalInputField = typeof(PlayerController).GetField("horizontalInput", flags);
        jumpQueuedField = typeof(PlayerController).GetField("jumpQueued", flags);
        if (horizontalInputField == null || jumpQueuedField == null)
        {
            Debug.LogError("[KC065] PlayerController 的 horizontalInput / jumpQueued 字段名发生变化，输入注入失效。");
        }
    }

    private float ReadPrivateFloat(string fieldName)
    {
        var field = typeof(PlayerController).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        return field != null ? (float)field.GetValue(player) : 0f;
    }

    private bool ReadPrivateBool(string fieldName)
    {
        var field = typeof(PlayerController).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        return field != null && (bool)field.GetValue(player);
    }

    private int ReadPrivateInt(string fieldName)
    {
        var field = typeof(PlayerController).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
        return field != null ? (int)field.GetValue(player) : 0;
    }

    private IEnumerator DiagnosisRoutine(int targetFrameRate, float seconds)
    {
        isRunning = true;
        Application.targetFrameRate = targetFrameRate;
        status = "E5/E6 diagnosis @ " + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate);
        yield return WaitUnscaledSeconds(KC065FrameRateKinematicsLayout.SettleSeconds);

        EnsureReferenceBody();
        ResetPlayerToStart();
        if (referenceBody != null)
        {
            var referenceStart = new Vector2(
                KC065FrameRateKinematicsLayout.PlayerStartX + 30f,
                KC065FrameRateKinematicsLayout.PlayerStart.y);
            referenceBody.position = referenceStart;
            referenceBody.linearVelocity = Vector2.zero;
            referenceBody.gravityScale = 0f;
            Physics2D.SyncTransforms();
        }

        yield return WaitUntilSettled();

        var beforeProbe = FindFirstObjectByType<KC065StepTraceBeforeProbe>();
        if (beforeProbe != null)
        {
            beforeProbe.Clear();
            beforeProbe.Recording = true;
        }

        stepSamples.Clear();
        fixedStepsInPhase = 0;
        stepTraceActive = true;
        referenceDriveActive = true;

        var playerStartX = playerBody.position.x;
        var referenceStartX = referenceBody != null ? referenceBody.position.x : 0f;
        var startReal = Time.unscaledTime;
        var startGame = Time.time;
        injectHorizontal = !manualInput;
        yield return WaitUnscaledSeconds(seconds);
        injectHorizontal = false;
        stepTraceActive = false;
        referenceDriveActive = false;

        if (beforeProbe != null)
        {
            beforeProbe.Recording = false;
            beforeProbe.WriteCsv("E5_before_" + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate));
        }

        var realSeconds = Time.unscaledTime - startReal;
        var gameSeconds = Time.time - startGame;
        var playerDeltaX = playerBody.position.x - playerStartX;
        var referenceDeltaX = referenceBody != null ? referenceBody.position.x - referenceStartX : 0f;

        var traversals = 0;
        var airborneDescentSteps = 0;
        var noBottomContact = 0;
        var refStepSum = 0f;
        for (var i = 1; i < stepSamples.Count; i++)
        {
            if (stepSamples[i].StepTraversalCount > stepSamples[i - 1].StepTraversalCount)
            {
                traversals++;
            }

            if (stepSamples[i].AirborneDescent)
            {
                airborneDescentSteps++;
            }

            if (!stepSamples[i].HasBottomContact)
            {
                noBottomContact++;
            }

            refStepSum += stepSamples[i].ReferenceX - stepSamples[i - 1].ReferenceX;
        }

        WriteStepCsv("E5E6_" + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate));
        lastReport = string.Format(
            "E5/E6 @{0}: fps={1:F1} 玩家位移/秒={2:F3} 参照刚体位移/秒={3:F3} 步数={4} 步/秒={5:F1} 游戏/真实={6:F4} " +
            "| 台阶跨越触发={7} 离地判定步={8} 无底接触步={9} 参照步均Δx={10:F5}",
            KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate),
            measuredFps,
            realSeconds > 0f ? playerDeltaX / realSeconds : 0f,
            realSeconds > 0f ? referenceDeltaX / realSeconds : 0f,
            stepSamples.Count,
            realSeconds > 0f ? stepSamples.Count / realSeconds : 0f,
            realSeconds > 0f ? gameSeconds / realSeconds : 0f,
            traversals,
            airborneDescentSteps,
            noBottomContact,
            stepSamples.Count > 1 ? refStepSum / (stepSamples.Count - 1) : 0f);
        Debug.Log("[KC065] " + lastReport);
        Application.targetFrameRate = -1;
        status = lastReport;
        isRunning = false;
    }

    private void EnsureReferenceBody()
    {
        if (referenceBody != null)
        {
            return;
        }

        var referenceObject = new GameObject("KC065_ReferenceBody");
        referenceObject.transform.position = new Vector3(
            KC065FrameRateKinematicsLayout.PlayerStartX + 30f,
            KC065FrameRateKinematicsLayout.PlayerStart.y,
            0f);
        referenceBody = referenceObject.AddComponent<Rigidbody2D>();
        referenceBody.gravityScale = 0f;
        referenceBody.interpolation = RigidbodyInterpolation2D.None;

        // Render it like the player: interpolation only has an effect on a rendered body.
        var renderer = referenceObject.AddComponent<SpriteRenderer>();
        renderer.sprite = CreateReferenceSprite();
        renderer.color = new Color(0.9f, 0.4f, 0.4f, 0.9f);

        // Same collider footprint and material as the player, so contact behaviour is comparable.
        var playerCollider = player != null ? player.GetComponent<Collider2D>() : null;
        var box = referenceObject.AddComponent<BoxCollider2D>();
        referenceCollider = box;
        if (playerCollider != null)
        {
            box.size = new Vector2(playerCollider.bounds.size.x, playerCollider.bounds.size.y);
            box.sharedMaterial = playerCollider.sharedMaterial;
        }
    }

    private static Sprite referenceSprite;

    private static Sprite CreateReferenceSprite()
    {
        if (referenceSprite != null)
        {
            return referenceSprite;
        }

        referenceSprite = Sprite.Create(
            Texture2D.whiteTexture,
            new Rect(0f, 0f, 1f, 1f),
            new Vector2(0.5f, 0.5f),
            1f);
        referenceSprite.name = "KC065_ReferenceSprite";
        referenceSprite.hideFlags = HideFlags.DontSave;
        return referenceSprite;
    }

    private IEnumerator VelocityOverrideRoutine(int targetFrameRate, float seconds)
    {
        isRunning = true;
        Application.targetFrameRate = targetFrameRate;
        status = "E2 velocity override @ " + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate);
        yield return WaitUnscaledSeconds(KC065FrameRateKinematicsLayout.SettleSeconds);

        ResetPlayerToStart();
        yield return WaitUntilSettled();

        stepSamples.Clear();
        fixedStepsInPhase = 0;
        playerWasEnabled = player != null && player.enabled;
        if (player != null)
        {
            player.enabled = false;
        }

        velocityOverrideSpeed = 3.4f;
        velocityOverrideActive = true;
        stepTraceActive = true;

        var startX = playerBody.position.x;
        var startReal = Time.unscaledTime;
        var startGame = Time.time;
        yield return WaitUnscaledSeconds(seconds);

        var realSeconds = Time.unscaledTime - startReal;
        var gameSeconds = Time.time - startGame;
        var deltaX = playerBody.position.x - startX;
        var steps = fixedStepsInPhase;

        velocityOverrideActive = false;
        stepTraceActive = false;
        if (player != null)
        {
            player.enabled = playerWasEnabled;
        }

        WriteStepCsv("E2_velocityOverride_" + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate));
        lastReport = string.Format(
            "E2 velocityOverride @{0}: fps={1:F1} deltaX={2:F4} 位移/秒={3:F3} 步数={4} 步/秒={5:F1} 游戏/真实={6:F4}",
            KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate),
            measuredFps,
            deltaX,
            realSeconds > 0f ? deltaX / realSeconds : 0f,
            steps,
            realSeconds > 0f ? steps / realSeconds : 0f,
            realSeconds > 0f ? gameSeconds / realSeconds : 0f);
        Debug.Log("[KC065] " + lastReport);
        Application.targetFrameRate = -1;
        status = lastReport;
        isRunning = false;
    }

    private IEnumerator StepTraceRoutine(int targetFrameRate, float seconds)
    {
        isRunning = true;
        Application.targetFrameRate = targetFrameRate;
        status = "E1 step trace @ " + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate);
        yield return WaitUnscaledSeconds(KC065FrameRateKinematicsLayout.SettleSeconds);

        ResetPlayerToStart();
        yield return WaitUntilSettled();

        stepSamples.Clear();
        fixedStepsInPhase = 0;
        stepTraceActive = true;

        var beforeProbe = FindFirstObjectByType<KC065StepTraceBeforeProbe>();
        if (beforeProbe != null)
        {
            beforeProbe.Clear();
            beforeProbe.Recording = true;
        }

        var startX = playerBody.position.x;
        var startReal = Time.unscaledTime;
        var startGame = Time.time;
        injectHorizontal = !manualInput;
        yield return WaitUnscaledSeconds(seconds);
        injectHorizontal = false;

        stepTraceActive = false;
        if (beforeProbe != null)
        {
            beforeProbe.Recording = false;
            beforeProbe.WriteCsv("E1_before_" + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate));
        }

        var realSeconds = Time.unscaledTime - startReal;
        var gameSeconds = Time.time - startGame;
        var deltaX = playerBody.position.x - startX;
        var steps = stepSamples.Count;

        var zeroInputSteps = 0;
        for (var i = 1; i < stepSamples.Count; i++)
        {
            if (Mathf.Abs(stepSamples[i].HorizontalInput) <= 0.01f)
            {
                zeroInputSteps++;
            }
        }

        WriteStepCsv("E1_stepTrace_" + KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate));
        lastReport = string.Format(
            "E1 stepTrace @{0}: fps={1:F1} deltaX={2:F4} 位移/秒={3:F3} 步数={4} 步/秒={5:F1} " +
            "游戏/真实={6:F4} 输入为0的步数={7}/{8}",
            KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate),
            measuredFps,
            deltaX,
            realSeconds > 0f ? deltaX / realSeconds : 0f,
            steps,
            realSeconds > 0f ? steps / realSeconds : 0f,
            realSeconds > 0f ? gameSeconds / realSeconds : 0f,
            zeroInputSteps,
            Mathf.Max(0, stepSamples.Count - 1));
        Debug.Log("[KC065] " + lastReport);
        Application.targetFrameRate = -1;
        status = lastReport;
        isRunning = false;
    }

    private void WriteStepCsv(string label)
    {
        var builder = new StringBuilder(4096);
        builder.Append("step,fixedTime,realTime,x,y,velocityX,velocityY,horizontalInput,jumpQueued,gravityScale,grounded,")
            .Append("playerDrivenSpeed,animationSpeed,hasBottomContact,belowFeet,stepTraversalCount,airborneDescent,referenceX\n");
        foreach (var stepSample in stepSamples)
        {
            builder.Append(stepSample.Step).Append(',')
                .Append(stepSample.FixedTime.ToString("F4")).Append(',')
                .Append(stepSample.RealTime.ToString("F5")).Append(',')
                .Append(stepSample.X.ToString("F5")).Append(',')
                .Append(stepSample.Y.ToString("F5")).Append(',')
                .Append(stepSample.VelocityX.ToString("F4")).Append(',')
                .Append(stepSample.VelocityY.ToString("F4")).Append(',')
                .Append(stepSample.HorizontalInput.ToString("F3")).Append(',')
                .Append(stepSample.JumpQueued ? 1 : 0).Append(',')
                .Append(stepSample.GravityScale.ToString("F3")).Append(',')
                .Append(stepSample.Grounded ? 1 : 0).Append(',')
                .Append(stepSample.PlayerDrivenSpeed.ToString("F3")).Append(',')
                .Append(stepSample.AnimationSpeed.ToString("F3")).Append(',')
                .Append(stepSample.HasBottomContact ? 1 : 0).Append(',')
                .Append(stepSample.BelowFeet).Append(',')
                .Append(stepSample.StepTraversalCount).Append(',')
                .Append(stepSample.AirborneDescent ? 1 : 0).Append(',')
                .Append(stepSample.ReferenceX.ToString("F5")).Append('\n');
        }

        try
        {
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "KC065_" + label + ".csv"), builder.ToString());
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[KC065] step CSV 写入失败: " + exception.Message);
        }
    }

    private float MeanVelocity(int first, int last)
    {
        var sum = 0f;
        for (var i = first; i <= last; i++)
        {
            sum += samples[i].VelocityX;
        }

        return sum / (last - first + 1);
    }

    private float MinVelocity(int first, int last)
    {
        var min = float.PositiveInfinity;
        for (var i = first; i <= last; i++)
        {
            min = Mathf.Min(min, samples[i].VelocityX);
        }

        return min;
    }

    private float MaxVelocity(int first, int last)
    {
        var max = float.NegativeInfinity;
        for (var i = first; i <= last; i++)
        {
            max = Mathf.Max(max, samples[i].VelocityX);
        }

        return max;
    }

    private float MaxVelocityY(int first, int last)
    {
        var max = float.NegativeInfinity;
        for (var i = first; i <= last; i++)
        {
            max = Mathf.Max(max, samples[i].VelocityY);
        }

        return max;
    }

    private float MaxGravityScale(int first, int last)
    {
        var max = 0f;
        for (var i = first; i <= last; i++)
        {
            max = Mathf.Max(max, samples[i].GravityScale);
        }

        return max;
    }

    private float ApexOffset(int first, int last, bool useRender)
    {
        var baseline = useRender ? samples[first].RenderY : samples[first].PhysicsY;
        var apex = baseline;
        for (var i = first; i <= last; i++)
        {
            apex = Mathf.Max(apex, useRender ? samples[i].RenderY : samples[i].PhysicsY);
        }

        return apex - baseline;
    }

    private float SecondsToApex(int first, int last)
    {
        var baseline = samples[first].PhysicsY;
        var apex = baseline;
        var apexTime = samples[first].RealTime;
        for (var i = first; i <= last; i++)
        {
            if (samples[i].PhysicsY > apex)
            {
                apex = samples[i].PhysicsY;
                apexTime = samples[i].RealTime;
            }
        }

        return apexTime - samples[first].RealTime;
    }

    private string BuildSummaryLog()
    {
        var summary = new StringBuilder();
        summary.Append("summary\n");
        summary.Append(GetSummary());
        return summary.ToString();
    }

    private void AppendConditionSummary(StringBuilder summary, int targetFrameRate)
    {
        AppendKindSummary(summary, targetFrameRate, "travel");
        AppendKindSummary(summary, targetFrameRate, "jump");
    }

    private void AppendKindSummary(StringBuilder summary, int targetFrameRate, string kind)
    {
        var count = 0;
        var physicsPerSecond = 0f;
        var renderPerSecond = 0f;
        var stepsPerSecond = 0f;
        var gamePerReal = 0f;
        var apexPhysics = 0f;
        var apexRender = 0f;
        var velocity = 0f;
        var measuredFpsTotal = 0f;
        var focusedCount = 0;
        foreach (var result in results)
        {
            if (result.TargetFrameRate != targetFrameRate || result.Kind != kind || result.Manual)
            {
                continue;
            }

            count++;
            physicsPerSecond += result.PhysicsDeltaX / result.RealSeconds;
            renderPerSecond += result.RenderDeltaX / result.RealSeconds;
            stepsPerSecond += result.FixedSteps / result.RealSeconds;
            gamePerReal += result.GameSeconds / result.RealSeconds;
            apexPhysics += result.PhysicsApex;
            apexRender += result.RenderApex;
            velocity += result.VelocityMean;
            measuredFpsTotal += result.MeasuredFps;
            if (result.EditorFocused)
            {
                focusedCount++;
            }
        }

        if (count == 0)
        {
            return;
        }

        summary.Append(string.Format(
            "{0} {1}: 实测FPS {2:F1}  物理位移/秒 {3:F3}  渲染位移/秒 {4:F3}  速度均值 {5:F3}  步/秒 {6:F1}  游戏时间/真实 {7:F3}",
            KC065FrameRateKinematicsLayout.ConditionLabel(targetFrameRate),
            kind,
            measuredFpsTotal / count,
            physicsPerSecond / count,
            renderPerSecond / count,
            velocity / count,
            stepsPerSecond / count,
            gamePerReal / count));

        if (kind == "jump")
        {
            summary.Append(string.Format(
                "  最高点 物理 {0:F3} / 渲染 {1:F3}",
                apexPhysics / count,
                apexRender / count));
        }

        summary.Append("  (n=").Append(count).Append(", focused=").Append(focusedCount)
            .Append(")\n");
    }

    private static string CsvPath()
    {
        return Path.Combine(Application.persistentDataPath, CsvFileName);
    }

    private void WriteCsv()
    {
        csv.Clear();
        csv.Append("condition,kind,round,manual,frame,realTime,gameTime,fixedTime,physicsX,physicsY,renderX,renderY,velocityX,velocityY,gravityScale,grounded\n");
        foreach (var sample in samples)
        {
            csv.Append(sample.Condition).Append(',')
                .Append(sample.Kind).Append(',')
                .Append(sample.Round).Append(',')
                .Append(sample.Manual ? 1 : 0).Append(',')
                .Append(sample.Frame).Append(',')
                .Append(sample.RealTime.ToString("F5")).Append(',')
                .Append(sample.GameTime.ToString("F5")).Append(',')
                .Append(sample.FixedTime.ToString("F5")).Append(',')
                .Append(sample.PhysicsX.ToString("F6")).Append(',')
                .Append(sample.PhysicsY.ToString("F6")).Append(',')
                .Append(sample.RenderX.ToString("F6")).Append(',')
                .Append(sample.RenderY.ToString("F6")).Append(',')
                .Append(sample.VelocityX.ToString("F4")).Append(',')
                .Append(sample.VelocityY.ToString("F4")).Append(',')
                .Append(sample.GravityScale.ToString("F3")).Append(',')
                .Append(sample.Grounded ? 1 : 0).Append('\n');
        }

        try
        {
            File.WriteAllText(CsvPath(), csv.ToString());
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[KC065] CSV 写入失败: " + exception.Message);
        }
    }

    private void WriteRoundCsv()
    {
        var roundCsv = new StringBuilder(2048);
        roundCsv.Append("condition,kind,round,manual,editorFocused,measuredFps,realSeconds,gameSeconds,physicsDeltaX,renderDeltaX,")
            .Append("physicsPerSecond,renderPerSecond,fixedSteps,stepsPerSecond,gamePerReal,fixedDeltaTime,vSyncCount,")
            .Append("velocityMean,velocityMin,velocityMax,physicsApex,renderApex,secondsToPhysicsApex,")
            .Append("configuredJumpVelocity,observedTakeoffVelocityY,observedGravityScale\n");
        foreach (var result in results)
        {
            var physicsPerSecond = result.RealSeconds > 0f ? result.PhysicsDeltaX / result.RealSeconds : 0f;
            var renderPerSecond = result.RealSeconds > 0f ? result.RenderDeltaX / result.RealSeconds : 0f;
            var stepsPerSecond = result.RealSeconds > 0f ? result.FixedSteps / result.RealSeconds : 0f;
            var gamePerReal = result.RealSeconds > 0f ? result.GameSeconds / result.RealSeconds : 0f;
            roundCsv.Append(result.TargetFrameRate).Append(',')
                .Append(result.Kind).Append(',')
                .Append(result.Round).Append(',')
                .Append(result.Manual ? 1 : 0).Append(',')
                .Append(result.EditorFocused ? 1 : 0).Append(',')
                .Append(result.MeasuredFps.ToString("F2")).Append(',')
                .Append(result.RealSeconds.ToString("F4")).Append(',')
                .Append(result.GameSeconds.ToString("F4")).Append(',')
                .Append(result.PhysicsDeltaX.ToString("F5")).Append(',')
                .Append(result.RenderDeltaX.ToString("F5")).Append(',')
                .Append(physicsPerSecond.ToString("F4")).Append(',')
                .Append(renderPerSecond.ToString("F4")).Append(',')
                .Append(result.FixedSteps).Append(',')
                .Append(stepsPerSecond.ToString("F2")).Append(',')
                .Append(gamePerReal.ToString("F4")).Append(',')
                .Append(result.FixedDeltaTime.ToString("F4")).Append(',')
                .Append(result.VSyncCount).Append(',')
                .Append(result.VelocityMean.ToString("F4")).Append(',')
                .Append(result.VelocityMin.ToString("F4")).Append(',')
                .Append(result.VelocityMax.ToString("F4")).Append(',')
                .Append(result.PhysicsApex.ToString("F5")).Append(',')
                .Append(result.RenderApex.ToString("F5")).Append(',')
                .Append(result.SecondsToPhysicsApex.ToString("F4")).Append(',')
                .Append(result.ConfiguredJumpVelocity.ToString("F3")).Append(',')
                .Append(result.ObservedTakeoffVelocityY.ToString("F3")).Append(',')
                .Append(result.ObservedGravityScale.ToString("F3")).Append('\n');
        }

        try
        {
            File.WriteAllText(Path.Combine(Application.persistentDataPath, RoundCsvFileName), roundCsv.ToString());
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[KC065] round CSV 写入失败: " + exception.Message);
        }
    }

    private void OnGUI()
    {
        if (Time.unscaledTime >= hudRefreshAt)
        {
            hudRefreshAt = Time.unscaledTime + 0.25f;
            cachedLiveLine = string.Format(
                "live: physicsX {0:F3}  renderX {1:F3}  vx {2:F3}  vy {3:F3}  grounded {4}  manual {5}",
                playerBody != null ? playerBody.position.x : 0f,
                player != null ? player.transform.position.x : 0f,
                playerBody != null ? playerBody.linearVelocity.x : 0f,
                playerBody != null ? playerBody.linearVelocity.y : 0f,
                player != null && player.IsGrounded,
                manualInput);
        }

        GUI.Box(new Rect(16f, 16f, 980f, 250f), "KC065 - Frame Rate Kinematics");
        GUI.Label(new Rect(30f, 42f, 950f, 22f),
            "1 = 60fps condition, 2 = uncapped(~250) condition, 0 = clear, M = manual input (real keys).");
        GUI.Label(new Rect(30f, 66f, 950f, 22f),
            string.Format("status: {0}   measuredFps: {1:F1}   targetFrameRate: {2}   fixedDelta: {3:F4}   vSync: {4}",
                status, measuredFps, Application.targetFrameRate, Time.fixedDeltaTime, QualitySettings.vSyncCount));
        GUI.Label(new Rect(30f, 90f, 950f, 22f), cachedLiveLine);
        GUI.Label(new Rect(30f, 118f, 950f, 140f), cachedSummary);
    }

    private struct FrameSample
    {
        public int Condition;
        public string Kind;
        public int Round;
        public int Frame;
        public float RealTime;
        public float GameTime;
        public float FixedTime;
        public float PhysicsX;
        public float PhysicsY;
        public float RenderX;
        public float RenderY;
        public float VelocityX;
        public float VelocityY;
        public float GravityScale;
        public bool Grounded;
        public bool Manual;
    }

    private struct StepSample
    {
        public int Step;
        public float FixedTime;
        public float RealTime;
        public float X;
        public float Y;
        public float VelocityX;
        public float VelocityY;
        public float HorizontalInput;
        public bool JumpQueued;
        public float GravityScale;
        public bool Grounded;
        public float PlayerDrivenSpeed;
        public float AnimationSpeed;
        public bool HasBottomContact;
        public int BelowFeet;
        public int StepTraversalCount;
        public bool AirborneDescent;
        public float ReferenceX;
    }

    private sealed class RoundResult
    {
        public string Kind;
        public int TargetFrameRate;
        public int Round;
        public bool Manual;
        public bool EditorFocused;
        public float MeasuredFps;
        public float RealSeconds;
        public float GameSeconds;
        public float PhysicsDeltaX;
        public float RenderDeltaX;
        public int FixedSteps;
        public float FixedDeltaTime;
        public int VSyncCount;
        public float VelocityMean;
        public float VelocityMin;
        public float VelocityMax;
        public float PhysicsApex;
        public float RenderApex;
        public float SecondsToPhysicsApex;
        public float ConfiguredJumpVelocity;
        public float ObservedTakeoffVelocityY;
        public float ObservedGravityScale;
    }
}
