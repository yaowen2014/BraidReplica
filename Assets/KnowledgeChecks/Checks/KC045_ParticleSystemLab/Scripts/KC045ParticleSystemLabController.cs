using UnityEngine;

/// <summary>
/// A self-contained, runtime-editable Particle System laboratory.  All visuals
/// use Unity's built-in particle renderer; no project asset is referenced.
/// </summary>
public sealed class KC045ParticleSystemLabController : MonoBehaviour
{
    [SerializeField] private ParticleSystem[] stationPrefabs = new ParticleSystem[4];

    private readonly ParticleSystem[] systems = new ParticleSystem[4];
    private Transform lifecycleEmitter;
    private int selectedStation;
    private bool paused;
    private bool lifecycleUsesLocalSpace = true;
    private float emissionRate = 18f;
    private float burstCount = 24f;
    private float burstInterval = 2f;
    private float movementSpeed = 2.4f;
    private float movementGravity = 0.35f;
    private float movementWind = 0.7f;
    private float appearanceSize = 0.34f;
    private float lifetime = 2.5f;
    private int maxParticles = 80;
    private string lifecycleStatus = "循环播放中：Local simulation space";

    private static readonly string[] StationNames =
    {
        "1 发射", "2 形状与运动", "3 外观", "4 生命周期"
    };

    private void Awake()
    {
        BuildLaboratory();
        ApplyRuntimeParameters();
        ActivateParticleSystems();
    }

    private void Update()
    {
        if (lifecycleEmitter != null)
        {
            lifecycleEmitter.localPosition = new Vector3(Mathf.Sin(Time.time * 1.25f) * 0.9f, 0f, 0f);
        }

    }

    private void BuildLaboratory()
    {
        if (stationPrefabs == null || stationPrefabs.Length != 4)
        {
            throw new System.InvalidOperationException("KC045 requires four station prefab references.");
        }

        systems[0] = InstantiateStation(0, "EmissionStation", new Vector3(-6f, 1.3f, 0f));
        systems[1] = InstantiateStation(1, "MotionStation", new Vector3(-2f, 1.3f, 0f));
        systems[2] = InstantiateStation(2, "AppearanceStation", new Vector3(2f, 1.3f, 0f));

        var lifecycleRoot = new GameObject("LifecycleEmitterParent");
        lifecycleRoot.transform.SetParent(transform, false);
        lifecycleRoot.transform.localPosition = new Vector3(6f, 1.3f, 0f);
        lifecycleEmitter = lifecycleRoot.transform;
        systems[3] = InstantiateStation(3, "LifecycleStation", Vector3.zero, lifecycleRoot.transform);
        var stopReporter = systems[3].GetComponent<KC045ParticleSystemStopReporter>();
        if (stopReporter == null)
        {
            stopReporter = systems[3].gameObject.AddComponent<KC045ParticleSystemStopReporter>();
        }
        stopReporter.Owner = this;

        CreateGuideLine();
    }

    private ParticleSystem InstantiateStation(int prefabIndex, string instanceName, Vector3 localPosition, Transform parent = null)
    {
        var prefab = stationPrefabs[prefabIndex];
        if (prefab == null)
        {
            throw new System.InvalidOperationException($"KC045 station prefab {prefabIndex} is missing.");
        }

        var instance = Instantiate(prefab, parent == null ? transform : parent);
        instance.name = instanceName;
        instance.transform.localPosition = localPosition;
        instance.gameObject.SetActive(false);
        return instance;
    }

    private void CreateGuideLine()
    {
        var guide = new GameObject("StationGuide");
        guide.transform.SetParent(transform, false);
        var line = guide.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.SetPositions(new[] { new Vector3(-8.1f, -0.55f, 0f), new Vector3(8.1f, -0.55f, 0f) });
        line.startWidth = 0.025f;
        line.endWidth = 0.025f;
        line.startColor = new Color(0.38f, 0.52f, 0.75f, 0.7f);
        line.endColor = line.startColor;
    }

    private void ActivateParticleSystems()
    {
        foreach (var particleSystem in systems)
        {
            if (particleSystem == null) continue;
            particleSystem.gameObject.SetActive(true);
            particleSystem.Play(true);
        }
    }

    private void ApplyRuntimeParameters()
    {
        ApplyEmissionParameters();
        ApplyMotionParameters();
        ApplyAppearanceParameters();
        ApplyLifecycleParameters();
    }

    private void ApplyEmissionParameters()
    {
        var emission = systems[0].emission;
        emission.rateOverTime = emissionRate;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0.15f, (short)burstCount, (short)burstCount, 1, burstInterval) });
    }

    private void ApplyMotionParameters()
    {
        var ps = systems[1];
        var main = ps.main;
        main.startSpeed = movementSpeed;
        main.gravityModifier = movementGravity;
        var velocity = ps.velocityOverLifetime;
        velocity.x = movementWind;
    }

    private void ApplyAppearanceParameters()
    {
        var main = systems[2].main;
        main.startSize = appearanceSize;
    }

    private void ApplyLifecycleParameters()
    {
        var main = systems[3].main;
        main.startLifetime = lifetime;
        main.maxParticles = maxParticles;
        main.simulationSpace = lifecycleUsesLocalSpace ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
    }

    private void OnGUI()
    {
        DrawHeadings();
        var panel = new Rect(14f, Screen.height - 218f, Screen.width - 28f, 204f);
        GUI.Box(panel, GUIContent.none);
        GUILayout.BeginArea(new Rect(panel.x + 12f, panel.y + 9f, panel.width - 24f, panel.height - 16f));
        GUILayout.Label("Particle System Lab  ·  调参后直接观察上方四个独立粒子演示", GUI.skin.label);
        selectedStation = GUILayout.Toolbar(selectedStation, StationNames, GUILayout.Height(28));
        switch (selectedStation)
        {
            case 0: DrawEmissionControls(); break;
            case 1: DrawMotionControls(); break;
            case 2: DrawAppearanceControls(); break;
            case 3: DrawLifecycleControls(); break;
        }
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(paused ? "继续播放" : "暂停全部", GUILayout.Width(100))) TogglePause();
        if (GUILayout.Button("清除粒子", GUILayout.Width(85))) ClearAll();
        if (GUILayout.Button("恢复教学默认值", GUILayout.Width(135))) ResetDefaults();
        GUILayout.Label(StationObservation(), GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    private void DrawEmissionControls()
    {
        GUILayout.Label("Emission：Rate over Time 连续发射；Burst 在指定时刻额外喷发。Duration=3 秒，Start Delay=0.2 秒，Looping=开启。");
        GUILayout.BeginHorizontal();
        var changed = DrawSlider("Rate / sec", ref emissionRate, 0f, 60f);
        changed |= DrawSlider("Burst count", ref burstCount, 0f, 80f);
        changed |= DrawSlider("Burst interval", ref burstInterval, 0.5f, 4f);
        GUILayout.EndHorizontal();
        if (changed) ApplyEmissionParameters();
    }

    private void DrawMotionControls()
    {
        GUILayout.Label("Shape=Circle；Start Speed 决定初速度，Gravity Modifier 向下拉，Velocity over Lifetime 提供恒定风力，Noise 添加扰动。");
        GUILayout.BeginHorizontal();
        var changed = DrawSlider("Start speed", ref movementSpeed, 0f, 6f);
        changed |= DrawSlider("Gravity", ref movementGravity, -1f, 1.5f);
        changed |= DrawSlider("Wind X", ref movementWind, -2f, 2f);
        GUILayout.EndHorizontal();
        if (changed) ApplyMotionParameters();
    }

    private void DrawAppearanceControls()
    {
        GUILayout.Label("Color over Lifetime：洋红 → 蓝 → 白/透明；Size over Lifetime：先变大再扩散。它们叠加于 Start Size 之上。");
        GUILayout.BeginHorizontal();
        var changed = DrawSlider("Start size", ref appearanceSize, 0.05f, 0.9f);
        GUILayout.EndHorizontal();
        if (changed) ApplyAppearanceParameters();
    }

    private void DrawLifecycleControls()
    {
        GUILayout.Label("发射器会左右移动。Local 空间的粒子随它移动，World 空间的已发射粒子留在世界中；Stop Action=Callback。");
        GUILayout.BeginHorizontal();
        var changed = DrawSlider("Lifetime", ref lifetime, 0.3f, 6f);
        changed |= DrawSlider("Max particles", ref maxParticles, 5, 180);
        var requestedSpace = GUILayout.Toggle(lifecycleUsesLocalSpace, lifecycleUsesLocalSpace ? "Simulation Space: Local" : "Simulation Space: World", GUILayout.Width(190));
        if (requestedSpace != lifecycleUsesLocalSpace)
        {
            lifecycleUsesLocalSpace = requestedSpace;
            changed = true;
        }
        if (GUILayout.Button("停止发射并触发 Callback", GUILayout.Width(160))) StopLifecycle();
        if (GUILayout.Button("重新循环", GUILayout.Width(82))) RestartLifecycle();
        GUILayout.Label(lifecycleStatus, GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();
        if (changed) ApplyLifecycleParameters();
    }

    private void DrawHeadings()
    {
        var width = Screen.width / 4f;
        for (var i = 0; i < StationNames.Length; i++)
        {
            var rect = new Rect(i * width + 12f, 16f, width - 18f, 42f);
            GUI.Label(rect, StationNames[i] + "\n" + HeadingDetail(i));
        }
    }

    private static string HeadingDetail(int index)
    {
        return index switch
        {
            0 => "Rate / Burst / Delay",
            1 => "Shape / Speed / Gravity",
            2 => "Color / Size over Lifetime",
            _ => "Lifetime / Space / Stop Action"
        };
    }

    private string StationObservation()
    {
        return selectedStation switch
        {
            0 => "观察：Rate 增加密度；Burst 间隔改变脉冲节奏。",
            1 => "观察：重力与风会改变轨迹，Noise 让路径不规则。",
            2 => "观察：曲线模块按粒子年龄变化，不是按系统时间变化。",
            _ => "观察：切换 Local/World 后看已发射粒子是否跟随移动发射器。"
        };
    }

    private static bool DrawSlider(string label, ref float value, float min, float max)
    {
        GUILayout.BeginVertical(GUILayout.Width(170));
        GUILayout.Label($"{label}: {value:0.00}");
        var nextValue = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(155));
        GUILayout.EndVertical();
        if (Mathf.Approximately(value, nextValue)) return false;
        value = nextValue;
        return true;
    }

    private static bool DrawSlider(string label, ref int value, int min, int max)
    {
        GUILayout.BeginVertical(GUILayout.Width(170));
        GUILayout.Label($"{label}: {value}");
        var nextValue = Mathf.RoundToInt(GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(155)));
        GUILayout.EndVertical();
        if (value == nextValue) return false;
        value = nextValue;
        return true;
    }

    private void TogglePause()
    {
        paused = !paused;
        foreach (var ps in systems)
        {
            if (ps == null) continue;
            if (paused) ps.Pause(true); else ps.Play(true);
        }
    }

    private void ClearAll()
    {
        foreach (var ps in systems)
        {
            if (ps != null) ps.Clear(true);
        }
    }

    private void StopLifecycle()
    {
        var main = systems[3].main;
        main.loop = false;
        systems[3].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        lifecycleStatus = "已停止发射：最后一个粒子消失后应收到 Callback。";
    }

    private void RestartLifecycle()
    {
        var main = systems[3].main;
        main.loop = true;
        systems[3].Play(true);
        lifecycleStatus = "循环播放中：" + (lifecycleUsesLocalSpace ? "Local" : "World") + " simulation space";
    }

    private void ResetDefaults()
    {
        emissionRate = 18f;
        burstCount = 24f;
        burstInterval = 2f;
        movementSpeed = 2.4f;
        movementGravity = 0.35f;
        movementWind = 0.7f;
        appearanceSize = 0.34f;
        lifetime = 2.5f;
        maxParticles = 80;
        lifecycleUsesLocalSpace = true;
        paused = false;
        ApplyRuntimeParameters();
        foreach (var ps in systems)
        {
            if (ps == null) continue;
            var main = ps.main;
            main.loop = true;
            ps.Clear(true);
            ps.Play(true);
        }
        lifecycleStatus = "已恢复默认值：Local simulation space";
    }

    public void ReportLifecycleStopped()
    {
        lifecycleStatus = "Callback 已收到：该系统已停止，粒子已全部结束。";
    }
}

public sealed class KC045ParticleSystemStopReporter : MonoBehaviour
{
    public KC045ParticleSystemLabController Owner { get; set; }

    private void OnParticleSystemStopped()
    {
        Owner?.ReportLifecycleStopped();
    }
}
