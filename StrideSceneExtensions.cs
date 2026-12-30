#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Assets.Entities;
using Stride.Assets.Presentation.AssetEditors.SceneEditor.ViewModels;
using Stride.Assets.Presentation.AssetEditors.EntityHierarchyEditor.ViewModels;
using Stride.Core.Assets;
using Stride.Core.Assets.Editor.ViewModel;
using Stride.Core.Assets.Quantum;
using Stride.Core.IO;
using Stride.Core.Mathematics;
using Stride.Core.Presentation.Services;
using Stride.Core.Quantum;
using Stride.Engine;
using Stride.Rendering;

namespace StrideMcpPlugin.Editor;

internal static partial class StrideSceneOperations
{
    public static object GetComponentProperties(string entityName, string componentTypeName)
    {
        EntityViewModel entity = FindEntity(GetOpenSceneEditor(), entityName);
        EntityComponent component = FindComponent(entity, componentTypeName);
        return new { entity = entity.Name, component = component.GetType().FullName, values = StrideValues.Describe(component) };
    }

    public static object SetEntityMaterial(SessionViewModel session, string entityName, int index, string? materialUrl)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        var model = (ModelComponent)FindComponent(entity, nameof(ModelComponent));
        if (index < 0)
            throw new InvalidOperationException("The material index cannot be negative.");

        Material? material = string.IsNullOrWhiteSpace(materialUrl)
            ? null
            : StrideAssetOperations.MaterialReference(session, materialUrl);
        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            IObjectNode materials = GetNodeContainer(editor).GetOrCreateNode(model)[nameof(ModelComponent.Materials)].Target
                ?? throw new InvalidOperationException("The ModelComponent has no materials node.");
            var key = new NodeIndex(index);
            if (model.Materials.ContainsKey(index))
            {
                if (material is null)
                    materials.Remove(model.Materials[index]!, key);
                else
                    materials.Update(material, key);
            }
            else if (material is not null)
            {
                materials.Add(material, key);
            }
            editor.UndoRedoService.SetName(transaction, $"Set material {index} on '{entityName}'");
        }

        return new { entity = entity.Name, index, material = materialUrl };
    }

    public static object SetParent(string entityName, string? parentName)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        EntityViewModel? parent = string.IsNullOrWhiteSpace(parentName) ? null : FindEntity(editor, parentName);
        if (parent is not null && (parent == entity || EnumerateEntities(entity).Contains(parent)))
            throw new InvalidOperationException("An entity cannot be parented to itself or to one of its children.");

        var hierarchy = editor.Asset.Asset.Hierarchy;
        var parts = new AssetPartCollection<EntityDesign, Entity>();
        foreach (EntityViewModel item in EnumerateEntities(entity).Prepend(entity))
            parts.Add(hierarchy.Parts[item.AssetSideEntity.Id]);
        EntityDesign design = hierarchy.Parts[entity.AssetSideEntity.Id];
        string name = entity.Name;

        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            editor.ClearSelection();
            editor.Asset.AssetHierarchyPropertyGraph.RemovePartFromAsset(design);
            editor.Asset.AssetHierarchyPropertyGraph.AddPartToAsset(
                parts,
                design,
                parent?.AssetSideEntity,
                parent is null ? hierarchy.RootParts.Count : parent.AssetSideEntity.Transform.Children.Count);
            editor.UndoRedoService.SetName(transaction, $"Re-parent '{name}'");
        }

        return new { entity = name, parent = parent?.Name };
    }

    public static object DuplicateEntity(SessionViewModel session, string entityName, string newName)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        EnsureNameIsFree(editor, newName);
        var clone = CloneSubTree(session, editor, entity);
        Entity root = clone.RootParts.Single();
        root.Name = newName;
        Entity? parent = (entity.TransformParent as EntityViewModel)?.AssetSideEntity;

        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            editor.Asset.AssetHierarchyPropertyGraph.AddPartToAsset(
                clone.Parts,
                clone.Parts[root.Id],
                parent,
                parent is null ? editor.Asset.Asset.Hierarchy.RootParts.Count : parent.Transform.Children.Count);
            editor.UndoRedoService.SetName(transaction, $"Duplicate '{entityName}'");
        }

        return new { created = true, entity = newName, id = root.Id.ToString() };
    }

    public static object CreatePrefab(SessionViewModel session, string entityName, string name, string? folder)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        var clone = CloneSubTree(session, editor, entity);
        var prefab = new PrefabAsset();
        prefab.Hierarchy.RootParts.AddRange(clone.RootParts);
        foreach (EntityDesign design in clone.Parts.Values)
            prefab.Hierarchy.Parts.Add(design);
        return StrideAssetOperations.AddAsset(session, prefab, name, folder);
    }

    public static object InstantiatePrefab(SessionViewModel session, string prefabUrl, string? parentName)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        AssetViewModel asset = StrideAssetOperations.FindAsset(session, prefabUrl, typeof(PrefabAsset));
        EntityViewModel? parent = string.IsNullOrWhiteSpace(parentName) ? null : FindEntity(editor, parentName);
        var instance = ((PrefabAsset)asset.Asset).CreatePrefabInstance(editor.Asset.Url);
        var added = new List<string>();

        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            foreach (Entity root in instance.RootParts)
            {
                editor.Asset.AssetHierarchyPropertyGraph.AddPartToAsset(
                    instance.Parts,
                    instance.Parts[root.Id],
                    parent?.AssetSideEntity,
                    parent is null
                        ? editor.Asset.Asset.Hierarchy.RootParts.Count
                        : parent.AssetSideEntity.Transform.Children.Count);
                added.Add(root.Name);
            }
            editor.UndoRedoService.SetName(transaction, $"Instantiate '{prefabUrl}'");
        }

        return new { added, prefab = asset.Url, parent = parent?.Name };
    }

    private static AssetCompositeHierarchyData<EntityDesign, Entity> CloneSubTree(
        SessionViewModel session, SceneEditorViewModel editor, EntityViewModel entity) =>
        AssetCompositeHierarchyPropertyGraph<EntityDesign, Entity>.CloneSubHierarchies(
            session.AssetNodeContainer,
            editor.Asset.Asset,
            new[] { entity.AssetSideEntity.Id },
            SubHierarchyCloneFlags.GenerateNewIdsForIdentifiableObjects,
            out _);

    private static void EnsureNameIsFree(SceneEditorViewModel editor, string name)
    {
        ValidateName(name, nameof(name));
        if (EnumerateEntities(editor.HierarchyRoot).Any(entity =>
                string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"An entity named '{name}' already exists in this scene.");
    }
}

internal static partial class StrideSceneOperations
{
    public static (IObjectNode Root, IUndoRedoService Undo, string Target) ComponentRoot(
        string entityName, string componentTypeName)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        EntityComponent component = FindComponent(entity, componentTypeName);
        return (GetNodeContainer(editor).GetOrCreateNode(component), editor.UndoRedoService,
            $"{entity.Name}.{component.GetType().Name}");
    }

    /// <summary>Seeded random placement of prefab instances inside a box.</summary>
    public static object ScatterPrefab(
        SessionViewModel session, string prefabUrl, int count, float sizeX, float sizeZ,
        float centerX, float centerY, float centerZ, int seed, float minScale, float maxScale, string? parentName)
    {
        if (count is < 1 or > 1000)
            throw new InvalidOperationException("count must be between 1 and 1000.");
        if (minScale <= 0 || maxScale < minScale)
            throw new InvalidOperationException("Scales must be positive, with maxScale not below minScale.");

        SceneEditorViewModel editor = GetOpenSceneEditor();
        AssetViewModel asset = StrideAssetOperations.FindAsset(session, prefabUrl, typeof(PrefabAsset));
        EntityViewModel? parent = string.IsNullOrWhiteSpace(parentName) ? null : FindEntity(editor, parentName);
        var random = new Random(seed);
        float Between(float low, float high) => low + (float)random.NextDouble() * (high - low);

        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            for (int i = 0; i < count; i++)
            {
                var instance = ((PrefabAsset)asset.Asset).CreatePrefabInstance(editor.Asset.Url);
                var position = new Vector3(
                    centerX + Between(-sizeX / 2, sizeX / 2), centerY, centerZ + Between(-sizeZ / 2, sizeZ / 2));
                Quaternion turn = Quaternion.RotationY(Between(0, MathF.PI * 2));
                float scale = Between(minScale, maxScale);
                foreach (Entity root in instance.RootParts)
                {
                    root.Transform.Position = position + root.Transform.Position * scale;
                    root.Transform.Rotation = root.Transform.Rotation * turn;
                    root.Transform.Scale *= scale;
                    editor.Asset.AssetHierarchyPropertyGraph.AddPartToAsset(
                        instance.Parts,
                        instance.Parts[root.Id],
                        parent?.AssetSideEntity,
                        parent is null
                            ? editor.Asset.Asset.Hierarchy.RootParts.Count
                            : parent.AssetSideEntity.Transform.Children.Count);
                }
            }
            editor.UndoRedoService.SetName(transaction, $"Scatter {count} of '{prefabUrl}'");
        }

        return new { placed = count, prefab = asset.Url, seed };
    }
}
