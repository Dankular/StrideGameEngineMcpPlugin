#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Stride.Assets.Editor.ViewModels;
using Stride.Assets.Models;
using Stride.Assets.Presentation.ViewModels;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Assets.Presentation.ViewModels;
using Stride.Core.Quantum;
using Stride.Core.Serialization;
using Stride.Engine;

namespace StrideMcpPlugin.Editor;

/// <summary>Model inspection, morph target weights and bone attachment.</summary>
internal static partial class StrideSceneOperations
{
    public static object GetModelInfo(SessionViewModel session, string modelUrl)
    {
        AssetViewModel asset = StrideAssetOperations.FindAsset(session, modelUrl);
        if (asset.Asset is not ModelAsset model)
            throw new InvalidOperationException($"'{modelUrl}' is a {asset.AssetType.Name}; this reads imported model files.");
        (string? skeletonUrl, SkeletonAsset? skeleton) = SkeletonOf(session, model);
        return new
        {
            url = asset.Url,
            materials = model.Materials.Select((material, index) => new { index, slot = material.Name }).ToArray(),
            importMorphTargets = model.ImportMorphTargets,
            morphTargets = model.MorphTargetNames.ToArray(),
            skeleton = skeletonUrl,
            bones = skeleton?.Nodes.Select(node => new { node.Name, node.Depth, node.Preserve }).ToArray()
        };
    }

    public static object SetMorphWeights(SessionViewModel session, string entityName, JsonElement weights)
    {
        if (weights.ValueKind != JsonValueKind.Object || !weights.EnumerateObject().Any())
            throw new InvalidDataException("weights must be an object of morph target name to number.");
        var values = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (JsonProperty pair in weights.EnumerateObject())
        {
            if (pair.Value.ValueKind != JsonValueKind.Number || !float.IsFinite(pair.Value.GetSingle()))
                throw new InvalidDataException($"The weight of '{pair.Name}' must be a finite number.");
            values[pair.Name] = pair.Value.GetSingle();
        }

        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        var component = (ModelComponent)FindComponent(entity, nameof(ModelComponent));

        // Reject unknown names when the model asset lists its targets; Stride itself ignores them silently.
        string? url = component.Model is null ? null : AttachedReferenceManager.GetAttachedReference(component.Model)?.Url;
        if (url is not null && StrideAssetOperations.FindAsset(session, url).Asset is ModelAsset model)
        {
            string[] unknown = values.Keys.Where(name => !model.MorphTargetNames.Contains(name)).ToArray();
            if (unknown.Length > 0)
                throw new InvalidOperationException(
                    $"'{url}' has no morph target {string.Join(", ", unknown)}. Call get_model_info.");
        }

        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            IObjectNode settings = GetNodeContainer(editor).GetOrCreateNode(component)[nameof(ModelComponent.Morphs)].Target
                ?? throw new InvalidOperationException("The ModelComponent has no morph settings node.");
            IObjectNode dictionary = settings[nameof(ModelMorphSettings.Weights)].Target
                ?? throw new InvalidOperationException("The ModelComponent has no morph weights node.");
            foreach ((string name, float value) in values)
            {
                if (component.Morphs.Weights.ContainsKey(name))
                    dictionary.Update(value, new NodeIndex(name));
                else
                    dictionary.Add(value, new NodeIndex(name));
            }
            editor.UndoRedoService.SetName(transaction, $"Set morph weights on '{entity.Name}'");
        }
        return new { entity = entity.Name, weights = values };
    }

    public static object AttachToBone(SessionViewModel session, string entityName, string targetName, string boneName)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        EntityViewModel target = FindEntity(editor, targetName);
        if (entity == target)
            throw new InvalidOperationException("An entity cannot be attached to its own bone.");
        var model = (ModelComponent)FindComponent(target, nameof(ModelComponent));

        bool? preserved = CheckBone(session, model, boneName);

        var link = entity.Components.OfType<ModelNodeLinkComponent>().FirstOrDefault();
        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            NodeContainer container = GetNodeContainer(editor);
            if (link is null)
            {
                IObjectNode components = container.GetOrCreateNode(entity.AssetSideEntity)[nameof(Entity.Components)].Target
                    ?? throw new InvalidOperationException("The entity has no components node.");
                components.Add(new ModelNodeLinkComponent { Target = model, NodeName = boneName });
            }
            else
            {
                IObjectNode node = container.GetOrCreateNode(link);
                node[nameof(ModelNodeLinkComponent.Target)].Update(model);
                node[nameof(ModelNodeLinkComponent.NodeName)].Update(boneName);
            }
            editor.UndoRedoService.SetName(transaction, $"Attach '{entity.Name}' to {boneName}");
        }
        return new
        {
            entity = entity.Name,
            target = target.Name,
            bone = boneName,
            warning = PreserveWarning(preserved)
        };
    }

    /// <summary>Throws for an unknown bone; returns its Preserve flag, or null when the skeleton cannot be read.</summary>
    private static bool? CheckBone(SessionViewModel session, ModelComponent model, string boneName)
    {
        string? url = model.Model is null ? null : AttachedReferenceManager.GetAttachedReference(model.Model)?.Url;
        if (url is null || StrideAssetOperations.FindAsset(session, url).Asset is not ModelAsset asset
            || SkeletonOf(session, asset).Skeleton is not { } skeleton)
            return null;
        var node = skeleton.Nodes.FirstOrDefault(item => item.Name == boneName)
            ?? throw new InvalidOperationException($"The skeleton has no bone '{boneName}'. Call get_model_info.");
        return node.Preserve;
    }

    private static string? PreserveWarning(bool? preserved) => preserved == false
        ? "This bone is not marked Preserve in the skeleton asset, so it may be optimised away."
        : null;

    public static object FindEntities(string? nameContains, string? componentType)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        var matches = EnumerateEntities(editor.HierarchyRoot)
            .Where(entity => string.IsNullOrEmpty(nameContains)
                || (entity.Name?.Contains(nameContains, StringComparison.OrdinalIgnoreCase) ?? false))
            .Where(entity => string.IsNullOrEmpty(componentType) || entity.Components.Any(component =>
                component.GetType().Name == componentType || component.GetType().FullName == componentType))
            .ToArray();
        return new
        {
            count = matches.Length,
            entities = matches.Take(200).Select(entity => new
            {
                name = entity.Name,
                components = entity.Components.Select(component => component.GetType().Name).ToArray()
            }).ToArray()
        };
    }

    private static (string? Url, SkeletonAsset? Skeleton) SkeletonOf(SessionViewModel session, ModelAsset model)
    {
        string? url = model.Skeleton is null ? null : AttachedReferenceManager.GetAttachedReference(model.Skeleton)?.Url;
        return url is null ? (null, null) : (url, StrideAssetOperations.FindAsset(session, url).Asset as SkeletonAsset);
    }
}
