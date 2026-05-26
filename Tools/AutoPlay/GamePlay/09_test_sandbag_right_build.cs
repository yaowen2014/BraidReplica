//!timeout=2m
public static class SandbagRightBuildTest
{
    private const string TargetArtLevel = "ArtLevel_Kitchen";
    private static readonly UnityEngine.Vector3 TargetPlayerPosition = new UnityEngine.Vector3(-1.3f, 0.88f, -19.2f);
    private static readonly UnityEngine.Vector3 TargetPlayerEuler = new UnityEngine.Vector3(0f, -180f, 0f);
    private static readonly UnityEngine.Vector3 SecondBuildPlayerEuler = new UnityEngine.Vector3(0f, 90f, 0f);

    public static System.Collections.IEnumerator Run()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Sandbag right-build test start");

        ZombieCrisis.Core.GameManager gameManager = null;
        ZombieCrisis.Core.LevelProgressManager levelProgressManager = null;

        for (int i = 0; i < 120; i++)
        {
            gameManager = ZombieCrisis.Core.GameManager.Instance;
            levelProgressManager = ZombieCrisis.Core.LevelProgressManager.Instance;
            bool ready = gameManager != null &&
                         gameManager.Player1 != null &&
                         levelProgressManager != null &&
                         levelProgressManager.CurrentArtLevelSceneName == TargetArtLevel &&
                         gameManager.CurrentState == ZombieCrisis.Core.GameState.Playing &&
                         gameManager.CurrentPhase == ZombieCrisis.Core.LevelPhase.Preparation;
            if (ready)
            {
                break;
            }

            yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
        }

        if (gameManager == null || gameManager.Player1 == null)
        {
            yield return "FAIL: Player1 not ready";
            yield break;
        }

        if (levelProgressManager == null || levelProgressManager.CurrentArtLevelSceneName != TargetArtLevel)
        {
            yield return "FAIL: Art level not ready";
            yield break;
        }

        if (gameManager.CurrentPhase != ZombieCrisis.Core.LevelPhase.Preparation)
        {
            yield return $"FAIL: CurrentPhase={gameManager.CurrentPhase}";
            yield break;
        }

        UnityEngine.GameObject player = gameManager.Player1;
        SetPlayerPose(player, TargetPlayerPosition, TargetPlayerEuler);
        yield return null;
        SetPlayerPose(player, TargetPlayerPosition, TargetPlayerEuler);
        yield return new UnityEngine.WaitForSecondsRealtime(0.1f);

        sb.AppendLine($"Player1 pose={FormatVector(player.transform.position)} euler={FormatVector(player.transform.eulerAngles)}");

        ZombieCrisis.Core.FacilityShopSystem shop = ZombieCrisis.Core.FacilityShopSystem.Instance;
        ZombieCrisis.Building.BuildingSystem buildingSystem = ZombieCrisis.Building.BuildingSystem.Instance;
        ZombieCrisis.Core.EconomyManager economy = ZombieCrisis.Core.EconomyManager.Instance;
        if (shop == null || buildingSystem == null || economy == null)
        {
            yield return $"FAIL: shop={shop != null} building={buildingSystem != null} economy={economy != null}";
            yield break;
        }

        int sandbagSlot;
        ZombieCrisis.Core.FacilityLoadoutEntryConfig sandbagEntry = FindSandbagEntry(shop, out sandbagSlot);
        if (sandbagEntry == null)
        {
            yield return "FAIL: Sandbag entry not found";
            yield break;
        }

        int buildCost = ZombieCrisis.Inventory.FacilityBuildCostResolver.ResolveBuildCost(sandbagEntry);
        int requiredMaterials = buildCost * 2;
        if (economy.TeamMaterials < requiredMaterials)
        {
            economy.AddTeamMaterials(requiredMaterials - economy.TeamMaterials);
        }

        sb.AppendLine($"Sandbag slot={sandbagSlot} label={GetEntryLabel(sandbagEntry)} buildCost={buildCost} materials={economy.TeamMaterials}");

        var beforeIds = GetSandbagInstanceIds();
        shop.SelectSlot(sandbagSlot, 1, player.transform);
        yield return null;

        ZombieCrisis.Building.BuildPreview preview = GetPlayerPreview(buildingSystem, 1);
        if (preview == null)
        {
            yield return "FAIL: BuildPreview_P1 not found";
            yield break;
        }

        UnityEngine.Vector3 firstPreviewPosition = preview.PreviewPosition;
        bool firstPreviewAllowed = preview.TryEvaluatePlacementAt(
            preview.PreviewPosition,
            preview.CurrentRotation,
            out UnityEngine.Vector3 firstValidatedPosition,
            out _,
            out string firstBlockingReason);

        bool firstBuildResult = buildingSystem.TryBuild(1);
        yield return new UnityEngine.WaitForSecondsRealtime(0.1f);

        UnityEngine.GameObject firstSandbag = FindNewSandbag(beforeIds, firstPreviewPosition);
        sb.AppendLine($"First preview={FormatVector(firstPreviewPosition)} validated={FormatVector(firstValidatedPosition)} allowed={firstPreviewAllowed} reason={NormalizeReason(firstBlockingReason)}");
        sb.AppendLine($"First build result={firstBuildResult} firstSandbag={(firstSandbag != null ? firstSandbag.name : "null")}");

        if (!firstBuildResult || firstSandbag == null)
        {
            yield return "FAIL: First sandbag build failed\n" + sb.ToString();
            yield break;
        }

        SetPlayerPose(player, TargetPlayerPosition, SecondBuildPlayerEuler);
        yield return null;
        SetPlayerPose(player, TargetPlayerPosition, SecondBuildPlayerEuler);
        yield return new UnityEngine.WaitForSecondsRealtime(0.1f);

        bool secondPreviewAllowed = preview.TryEvaluatePlacementAt(
            preview.PreviewPosition,
            preview.CurrentRotation,
            out UnityEngine.Vector3 secondValidatedPosition,
            out _,
            out string secondBlockingReason);

        var afterFirstIds = GetSandbagInstanceIds();
        bool secondBuildResult = buildingSystem.TryBuild(1);
        yield return new UnityEngine.WaitForSecondsRealtime(0.1f);

        UnityEngine.GameObject secondSandbag = FindNewSandbag(afterFirstIds, secondValidatedPosition);
        float secondBuildDistance = secondSandbag != null
            ? UnityEngine.Vector3.Distance(secondSandbag.transform.position, firstSandbag.transform.position)
            : 0f;

        string screenshotPath = LambdaLabs.UnityAgentVision.GameViewCaptureUtility.CaptureGameViewWithUIToFile("sandbag_right_build_test");

        sb.AppendLine($"First sandbag position={FormatVector(firstSandbag.transform.position)} rotation={FormatVector(firstSandbag.transform.eulerAngles)}");
        sb.AppendLine($"Second build player pose={FormatVector(player.transform.position)} euler={FormatVector(player.transform.eulerAngles)}");
        sb.AppendLine($"Second preview={FormatVector(preview.PreviewPosition)} validated={FormatVector(secondValidatedPosition)} allowed={secondPreviewAllowed} reason={NormalizeReason(secondBlockingReason)}");
        sb.AppendLine($"Second build result={secondBuildResult} secondSandbag={(secondSandbag != null ? secondSandbag.name : "null")}");
        if (secondSandbag != null)
        {
            sb.AppendLine($"Second sandbag position={FormatVector(secondSandbag.transform.position)} rotation={FormatVector(secondSandbag.transform.eulerAngles)} distanceFromFirst={secondBuildDistance:F3}");
        }

        int totalSandbags = CountSandbags();
        sb.AppendLine($"Total sandbags now={totalSandbags}");
        sb.AppendLine($"Screenshot={screenshotPath}");

        if (!secondBuildResult || secondSandbag == null || secondBuildDistance <= 0.01f)
        {
            yield return "FAIL: Second sandbag build failed\n" + sb.ToString();
            yield break;
        }

        yield return "PASS\n" + sb.ToString();
    }

    private static void SetPlayerPose(UnityEngine.GameObject player, UnityEngine.Vector3 position, UnityEngine.Vector3 euler)
    {
        if (player == null)
        {
            return;
        }

        UnityEngine.CharacterController characterController = player.GetComponent<UnityEngine.CharacterController>();
        bool hadCharacterController = characterController != null;
        bool previousEnabled = hadCharacterController && characterController.enabled;

        if (hadCharacterController)
        {
            characterController.enabled = false;
        }

        player.transform.position = position;
        player.transform.rotation = UnityEngine.Quaternion.Euler(euler);

        if (hadCharacterController)
        {
            characterController.enabled = previousEnabled;
        }
    }

    private static ZombieCrisis.Core.FacilityLoadoutEntryConfig FindSandbagEntry(
        ZombieCrisis.Core.FacilityShopSystem shop,
        out int slotIndex)
    {
        slotIndex = -1;
        if (shop == null)
        {
            return null;
        }

        var field = typeof(ZombieCrisis.Core.FacilityShopSystem).GetField(
            "shopItems",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field == null)
        {
            return null;
        }

        var entries = field.GetValue(shop) as ZombieCrisis.Core.FacilityLoadoutEntryConfig[];
        if (entries == null)
        {
            return null;
        }

        for (int i = 0; i < entries.Length; i++)
        {
            ZombieCrisis.Core.FacilityLoadoutEntryConfig entry = entries[i];
            if (entry == null || entry.Prefab == null)
            {
                continue;
            }

            string label = GetEntryLabel(entry);
            if (ContainsSandbagToken(label) || ContainsSandbagToken(entry.Prefab.name))
            {
                slotIndex = i;
                return entry;
            }
        }

        return null;
    }

    private static bool ContainsSandbagToken(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        return value.IndexOf("Sandbag", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               value.IndexOf("沙袋", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string GetEntryLabel(ZombieCrisis.Core.FacilityLoadoutEntryConfig entry)
    {
        if (entry == null)
        {
            return "null";
        }

        if (!string.IsNullOrEmpty(entry.DisplayName))
        {
            return entry.DisplayName;
        }

        if (entry.Prefab != null && !string.IsNullOrEmpty(entry.Prefab.name))
        {
            return entry.Prefab.name;
        }

        return string.IsNullOrEmpty(entry.TechId) ? "null" : entry.TechId;
    }

    private static ZombieCrisis.Building.BuildPreview GetPlayerPreview(
        ZombieCrisis.Building.BuildingSystem buildingSystem,
        int playerSlot)
    {
        if (buildingSystem == null)
        {
            return null;
        }

        ZombieCrisis.Building.BuildPreview[] previews = buildingSystem.GetComponentsInChildren<ZombieCrisis.Building.BuildPreview>(true);
        foreach (ZombieCrisis.Building.BuildPreview preview in previews)
        {
            if (preview != null && preview.gameObject.name == $"BuildPreview_P{playerSlot}")
            {
                return preview;
            }
        }

        return null;
    }

    private static System.Collections.Generic.HashSet<int> GetSandbagInstanceIds()
    {
        var ids = new System.Collections.Generic.HashSet<int>();
        foreach (UnityEngine.GameObject sandbag in GetSandbagObjects())
        {
            ids.Add(sandbag.GetInstanceID());
        }

        return ids;
    }

    private static int CountSandbags()
    {
        int count = 0;
        foreach (UnityEngine.GameObject sandbag in GetSandbagObjects())
        {
            if (sandbag != null)
            {
                count++;
            }
        }

        return count;
    }

    private static UnityEngine.GameObject FindNewSandbag(
        System.Collections.Generic.HashSet<int> beforeIds,
        UnityEngine.Vector3 nearPosition)
    {
        UnityEngine.GameObject best = null;
        float bestDistance = float.MaxValue;

        foreach (UnityEngine.GameObject sandbag in GetSandbagObjects())
        {
            if (sandbag == null || beforeIds.Contains(sandbag.GetInstanceID()))
            {
                continue;
            }

            float distance = UnityEngine.Vector3.Distance(sandbag.transform.position, nearPosition);
            if (distance < bestDistance)
            {
                best = sandbag;
                bestDistance = distance;
            }
        }

        return best;
    }

    private static System.Collections.Generic.List<UnityEngine.GameObject> GetSandbagObjects()
    {
        var results = new System.Collections.Generic.List<UnityEngine.GameObject>();
        foreach (ZombieCrisis.Building.BuildableComponent buildable in ZombieCrisis.Building.BuildableComponent.ActiveBuildables)
        {
            if (buildable == null || buildable.IsDestroyed)
            {
                continue;
            }

            if (ContainsSandbagToken(buildable.BuildableName) || ContainsSandbagToken(buildable.gameObject.name))
            {
                results.Add(buildable.gameObject);
            }
        }

        return results;
    }

    private static string FormatVector(UnityEngine.Vector3 value)
    {
        return $"({value.x:F3}, {value.y:F3}, {value.z:F3})";
    }

    private static string NormalizeReason(string reason)
    {
        return string.IsNullOrEmpty(reason) ? "(none)" : reason;
    }
}
