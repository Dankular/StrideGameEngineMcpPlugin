#nullable enable

using System;
using System.IO;
using System.Linq;
using Stride.Assets.Editor.ViewModels;
using Stride.Assets.Entities;
using Stride.Assets.Presentation.ViewModels;
using Stride.BepuPhysics;
using Stride.BepuPhysics.Definitions.Colliders;
using Stride.Core.Assets;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Mathematics;
using Stride.Core.Quantum;
using Stride.Engine;

namespace StrideMcpPlugin.Editor;

/// <summary>Bepu colliders on entities and on skeleton bones (hit boxes). Needs Stride.BepuPhysics in the game.</summary>
internal static partial class StrideSceneOperations
{
    public static object AddCollider(string entityName, string shape, Vector3 size, string body)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel entity = FindEntity(editor, entityName);
        if (entity.Components.OfType<CollidableComponent>().Any())
            throw new InvalidOperationException($"'{entity.Name}' already has a body or static collider.");
        CollidableComponent component = Collidable(shape, size, body);
        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            IObjectNode components = GetNodeContainer(editor).GetOrCreateNode(entity.AssetSideEntity)[nameof(Entity.Components)].Target
                ?? throw new InvalidOperationException("The entity has no components node.");
            components.Add(component);
            editor.UndoRedoService.SetName(transaction, $"Add {shape} collider to '{entity.Name}'");
        }
        return new { entity = entity.Name, shape, body };
    }

    public static object AddBoneCollider(
        SessionViewModel session, string targetName, string boneName, string shape, Vector3 size, Vector3 offset)
    {
        SceneEditorViewModel editor = GetOpenSceneEditor();
        EntityViewModel target = FindEntity(editor, targetName);
        var model = (ModelComponent)FindComponent(target, nameof(ModelComponent));
        bool? preserved = CheckBone(session, model, boneName);

        // A body ignores ModelNodeLinkComponent, so the game needs the follow script.
        Type followType = ResolveComponentType("McpScripts.McpBoneCollider");
        var follow = (EntityComponent)Activator.CreateInstance(followType)!;
        followType.GetProperty("Model")!.SetValue(follow, model);
        followType.GetProperty("Bone")!.SetValue(follow, boneName);
        followType.GetProperty("Offset")!.SetValue(follow, offset);

        var hitbox = new Entity($"{target.Name}_{boneName}_collider");
        hitbox.Add(Collidable(shape, size, "kinematic"));
        hitbox.Add(follow);
        var design = new EntityDesign(hitbox);
        var parts = new AssetPartCollection<EntityDesign, Entity> { design };

        using (var transaction = editor.UndoRedoService.CreateTransaction())
        {
            editor.Asset.AssetHierarchyPropertyGraph.AddPartToAsset(
                parts, design, target.AssetSideEntity, target.AssetSideEntity.Transform.Children.Count);
            editor.UndoRedoService.SetName(transaction, $"Add collider on {boneName}");
        }
        return new { entity = hitbox.Name, bone = boneName, shape, warning = PreserveWarning(preserved) };
    }

    private static CollidableComponent Collidable(string shape, Vector3 size, string body)
    {
        if (size.X <= 0 || size.Y <= 0 || size.Z <= 0)
            throw new InvalidDataException("Collider dimensions must be positive.");
        ColliderBase collider = shape.ToLowerInvariant() switch
        {
            "box" => new BoxCollider { Size = size },
            "sphere" => new SphereCollider { Radius = size.X },
            "capsule" => new CapsuleCollider { Radius = size.X, Length = size.Y },
            _ => throw new InvalidDataException("shape must be box, sphere or capsule.")
        };
        var compound = new CompoundCollider();
        compound.Colliders.Add(collider);
        return body.ToLowerInvariant() switch
        {
            "static" => new StaticComponent { Collider = compound },
            "dynamic" => new BodyComponent { Collider = compound },
            "kinematic" => new BodyComponent { Collider = compound, Kinematic = true },
            _ => throw new InvalidDataException("body must be static, dynamic or kinematic.")
        };
    }
}
