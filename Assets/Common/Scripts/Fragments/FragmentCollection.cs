using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[CreateAssetMenu(menuName = "Braid Replica/Fragments/Fragment Collection", fileName = "FragmentCollection")]
public sealed class FragmentCollection : ScriptableObject
{
    public const string ResourcePath = "Fragments/FragmentCollection";

    [SerializeField] private List<FragmentDefinition> fragments = new();

    private Dictionary<string, FragmentDefinition> fragmentsById;

    public IReadOnlyList<FragmentDefinition> Fragments => fragments;

    public static FragmentCollection LoadDefault()
    {
        return Resources.Load<FragmentCollection>(ResourcePath);
    }

    public bool TryGet(string fragmentId, out FragmentDefinition definition)
    {
        EnsureIndex();
        return fragmentsById.TryGetValue(NormalizeId(fragmentId), out definition);
    }

    public List<FragmentDefinition> GetOrdered(int? worldId = null, string mapId = null)
    {
        var normalizedMapId = mapId?.Trim() ?? string.Empty;
        return fragments
            .Where(definition => definition != null &&
                                 (!worldId.HasValue || definition.WorldId == worldId.Value) &&
                                 (string.IsNullOrEmpty(normalizedMapId) || string.Equals(definition.MapId, normalizedMapId, StringComparison.Ordinal)))
            .OrderBy(definition => definition.WorldId)
            .ThenBy(definition => definition.MapId, StringComparer.Ordinal)
            .ThenBy(definition => definition.OrderInMap)
            .ThenBy(definition => definition.FragmentId, StringComparer.Ordinal)
            .ToList();
    }

    public List<string> ValidateDefinitions(SceneFlowCatalog catalog = null)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var orderKeys = new HashSet<string>(StringComparer.Ordinal);
        catalog ??= SceneFlowCatalog.LoadDefault();

        if (catalog == null)
        {
            errors.Add("Missing default SceneFlowCatalog. Fragment MapId values cannot be validated.");
        }

        for (var i = 0; i < fragments.Count; i++)
        {
            var definition = fragments[i];
            if (definition == null)
            {
                errors.Add($"Fragment entry at index {i} is null.");
                continue;
            }

            var fragmentId = definition.FragmentId;
            if (string.IsNullOrWhiteSpace(fragmentId))
            {
                errors.Add($"Fragment entry at index {i} has an empty FragmentId.");
            }
            else if (!ids.Add(fragmentId))
            {
                errors.Add($"FragmentId '{fragmentId}' is duplicated.");
            }

            if (definition.WorldId < 1)
            {
                errors.Add($"Fragment '{fragmentId}' has an invalid WorldId '{definition.WorldId}'.");
            }

            if (string.IsNullOrWhiteSpace(definition.MapId))
            {
                errors.Add($"Fragment '{fragmentId}' has an empty MapId.");
            }
            else if (catalog != null)
            {
                if (!catalog.TryGetMap(definition.MapId, out var map))
                {
                    errors.Add($"Fragment '{fragmentId}' references unknown MapId '{definition.MapId}'.");
                }
                else if (definition.WorldId != map.WorldId)
                {
                    errors.Add(
                        $"Fragment '{fragmentId}' has WorldId '{definition.WorldId}', but MapId '{definition.MapId}' belongs to WorldId '{map.WorldId}'.");
                }
            }

            if (definition.OrderInMap < 0)
            {
                errors.Add($"Fragment '{fragmentId}' has a negative OrderInMap.");
            }

            var orderKey = $"{definition.WorldId}:{definition.MapId}:{definition.OrderInMap}";
            if (!orderKeys.Add(orderKey))
            {
                errors.Add($"Fragment '{fragmentId}' duplicates WorldId/MapId/OrderInMap '{orderKey}'.");
            }

            if (definition.UncollectedSprite == null)
            {
                errors.Add($"Fragment '{fragmentId}' is missing UncollectedSprite.");
            }

            if (definition.CollectedSprite == null)
            {
                errors.Add($"Fragment '{fragmentId}' is missing CollectedSprite.");
            }
        }

        return errors;
    }

    public void ReplaceDefinitions(IEnumerable<FragmentDefinition> newDefinitions)
    {
        fragments = newDefinitions?.Where(definition => definition != null).ToList() ?? new List<FragmentDefinition>();
        RebuildIndex();
    }

    private void OnEnable()
    {
        RebuildIndex();
    }

    private void OnValidate()
    {
        RebuildIndex();
    }

    private void EnsureIndex()
    {
        if (fragmentsById == null)
        {
            RebuildIndex();
        }
    }

    private void RebuildIndex()
    {
        fragments ??= new List<FragmentDefinition>();
        fragmentsById = new Dictionary<string, FragmentDefinition>(StringComparer.Ordinal);
        for (var i = 0; i < fragments.Count; i++)
        {
            var definition = fragments[i];
            var fragmentId = definition?.FragmentId;
            if (string.IsNullOrWhiteSpace(fragmentId) || fragmentsById.ContainsKey(fragmentId))
            {
                continue;
            }

            fragmentsById.Add(fragmentId, definition);
        }
    }

    private static string NormalizeId(string fragmentId)
    {
        return fragmentId?.Trim() ?? string.Empty;
    }
}
