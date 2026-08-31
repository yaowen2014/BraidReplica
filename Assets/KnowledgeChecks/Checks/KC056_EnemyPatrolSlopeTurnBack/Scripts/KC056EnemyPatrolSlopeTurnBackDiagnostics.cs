using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class KC056EnemyPatrolSlopeTurnBackDiagnostics : MonoBehaviour
{
    [SerializeField] private EnemyPatrol[] turnBackEnemies;
    [SerializeField] private EnemyPatrol walkOffEnemy;
    [SerializeField, Min(0f)] private float firstTurnDeadline = 5f;
    [SerializeField, Min(0f)] private float oscillationRadius = 0.5f;
    [SerializeField, Min(0f)] private float oscillationWindow = 0.5f;
    [SerializeField, Min(0f)] private float walkOffDropDistance = 0.75f;

    private readonly Dictionary<EnemyPatrol, EnemyPatrol.HorizontalDirection> lastDirections = new();
    private readonly Dictionary<EnemyPatrol, Vector2> firstTurnPositions = new();
    private readonly Dictionary<EnemyPatrol, float> lastTurnTimes = new();
    private readonly HashSet<EnemyPatrol> observedFirstTurns = new();
    private readonly List<string> failures = new();
    private float walkOffStartY;
    private bool walkOffObserved;

    public string Summary { get; private set; } = "Waiting for patrol checks to start.";

    private void Start()
    {
        if (turnBackEnemies != null)
        {
            foreach (var enemy in turnBackEnemies)
            {
                if (enemy != null)
                {
                    lastDirections[enemy] = enemy.FacingDirection;
                }
            }
        }

        walkOffStartY = walkOffEnemy != null ? walkOffEnemy.transform.position.y : 0f;
    }

    private void FixedUpdate()
    {
        ObserveTurnBackEnemies();
        ObserveWalkOffEnemy();
        UpdateSummary();
    }

    private void ObserveTurnBackEnemies()
    {
        var enemies = new List<EnemyPatrol>(lastDirections.Keys);
        foreach (var enemy in enemies)
        {
            if (enemy == null)
            {
                continue;
            }

            var currentDirection = enemy.FacingDirection;
            if (currentDirection == lastDirections[enemy])
            {
                continue;
            }

            lastDirections[enemy] = currentDirection;
            var position = (Vector2)enemy.transform.position;
            if (observedFirstTurns.Add(enemy))
            {
                firstTurnPositions[enemy] = position;
                lastTurnTimes[enemy] = Time.time;
                continue;
            }

            var previousTurnPosition = firstTurnPositions[enemy];
            var previousTurnTime = lastTurnTimes[enemy];
            if (Time.time - previousTurnTime <= oscillationWindow &&
                Vector2.Distance(position, previousTurnPosition) <= oscillationRadius)
            {
                ReportFailure($"{enemy.name} 在 {oscillationWindow:F2} 秒内、{oscillationRadius:F2} 单位范围内再次转向，疑似抖动。");
            }

            firstTurnPositions[enemy] = position;
            lastTurnTimes[enemy] = Time.time;
        }

        if (Time.timeSinceLevelLoad < firstTurnDeadline)
        {
            return;
        }

        foreach (var enemy in enemies)
        {
            if (enemy != null && !observedFirstTurns.Contains(enemy))
            {
                ReportFailure($"{enemy.name} 未在 {firstTurnDeadline:F1} 秒内完成预期折返。");
            }
        }
    }

    private void ObserveWalkOffEnemy()
    {
        if (walkOffEnemy != null && walkOffEnemy.transform.position.y <= walkOffStartY - walkOffDropDistance)
        {
            walkOffObserved = true;
        }

        if (Time.timeSinceLevelLoad >= firstTurnDeadline && walkOffEnemy != null && !walkOffObserved)
        {
            ReportFailure($"{walkOffEnemy.name} 未按 WalkOff 配置离开平台。");
        }
    }

    private void UpdateSummary()
    {
        if (failures.Count > 0)
        {
            Summary = "FAIL: " + string.Join(" ", failures);
            return;
        }

        var expectedTurnCount = lastDirections.Count;
        Summary = $"TurnBack: {observedFirstTurns.Count}/{expectedTurnCount} 已折返；" +
                  $"WalkOff: {(walkOffEnemy == null ? "N/A" : walkOffObserved ? "已离开平台" : "等待中")}。";
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16f, 16f, 1040f, 74f), "KC056 - Enemy Patrol Slope TurnBack Validation");
        GUI.Label(new Rect(30f, 44f, 1010f, 32f), Summary);
    }

    private void ReportFailure(string failure)
    {
        if (failures.Contains(failure))
        {
            return;
        }

        failures.Add(failure);
        Debug.LogError($"KC056: {failure}", this);
    }
}
