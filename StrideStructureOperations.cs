#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Stride.Assets.Entities;
using Stride.Assets.Models;
using Stride.Core.Assets;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Assets.Presentation.ViewModels;
using Stride.Core.Mathematics;
using Stride.Core.Presentation.Services;
using Stride.Core.Quantum;
using Stride.Engine;
using Stride.Rendering;
using Stride.Rendering.ProceduralModels;

namespace StrideMcpPlugin.Editor;

/// <summary>Edits nested structure: particle emitters and modules, animation lists, and anything similar.</summary>
internal static class StrideStructureOperations
{
    public static object ListTypes(string baseType)
    {
        Type[] types = StrideGraphPath.CreatableTypes(StrideGraphPath.FindType(baseType));
        return new
        {
            baseType,
            count = types.Length,
            types = types.Take(200).Select(type => new
            {
                type = type.FullName,
                properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                    .Where(p => p.SetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0)
                    .Select(p => $"{p.Name}: {p.PropertyType.Name}")
                    .Concat(type.GetFields(BindingFlags.Instance | BindingFlags.Public)
                        .Where(f => !f.IsInitOnly)
                        .Select(f => $"{f.Name}: {f.FieldType.Name}"))
                    .ToArray()
            }).ToArray()
        };
    }

    public static object SetValue(SessionViewModel session, JsonElement arguments, string path, JsonElement value)
    {
        (IObjectNode root, IUndoRedoService undo, string target) = Root(session, arguments);
        using (var transaction = undo.CreateTransaction())
        {
            StrideGraphPath.Set(root, path, type => StrideValues.Convert(session, value, type));
            undo.SetName(transaction, $"Set {path} on '{target}'");
        }
        return new { updated = true, target, path };
    }

    public static object AddItem(
        SessionViewModel session, JsonElement arguments, string path,
        string? typeName, string? key, JsonElement? value, JsonElement? properties)
    {
        (IObjectNode root, IUndoRedoService undo, string target) = Root(session, arguments);
        IObjectNode collection = StrideGraphPath.Resolve(root, path);
        Type itemType = StrideGraphPath.ItemType(collection);

        object? item = value is JsonElement given
            ? StrideValues.Convert(session, given, itemType)
            : Create(session, itemType, typeName, properties);
        using (var transaction = undo.CreateTransaction())
        {
            StrideGraphPath.Add(collection, item ?? throw new InvalidDataException("Cannot add null."), key);
            undo.SetName(transaction, $"Add to {path} on '{target}'");
        }
        return new { added = true, target, path, type = item?.GetType().Name, key };
    }

    public static object RemoveItem(SessionViewModel session, JsonElement arguments, string path, string key)
    {
        (IObjectNode root, IUndoRedoService undo, string target) = Root(session, arguments);
        IObjectNode collection = StrideGraphPath.Resolve(root, path);
        using (var transaction = undo.CreateTransaction())
        {
            StrideGraphPath.Remove(collection, key);
            undo.SetName(transaction, $"Remove from {path} on '{target}'");
        }
        return new { removed = true, target, path, key };
    }

    public static object CreateProceduralModel(
        SessionViewModel session, string shape, string name, string? folder, string? materialUrl)
    {
        Type[] shapes = StrideGraphPath.CreatableTypes(typeof(PrimitiveProceduralModelBase));
        Type type = shapes.FirstOrDefault(item =>
                string.Equals(item.Name, shape + "ProceduralModel", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException(
                $"Unknown shape '{shape}'. Use one of: {string.Join(", ", shapes.Select(s => s.Name.Replace("ProceduralModel", "")))}.");
        var model = (PrimitiveProceduralModelBase)Activator.CreateInstance(type)!;
        if (!string.IsNullOrWhiteSpace(materialUrl))
            model.MaterialInstance.Material = StrideAssetOperations.MaterialReference(session, materialUrl);
        return StrideAssetOperations.AddAsset(session, new ProceduralModelAsset { Type = model }, name, folder);
    }

    private static object Create(SessionViewModel session, Type itemType, string? typeName, JsonElement? properties)
    {
        Type type = itemType;
        if (!string.IsNullOrWhiteSpace(typeName))
        {
            type = StrideGraphPath.CreatableTypes(itemType)
                .FirstOrDefault(item => item.Name == typeName || item.FullName == typeName)
                ?? throw new InvalidOperationException(
                    $"'{typeName}' cannot be added here. Call list_types with '{itemType.FullName}'.");
        }
        if (type.IsAbstract || type.IsInterface)
            throw new InvalidOperationException($"Give a type name. Call list_types with '{itemType.FullName}'.");

        object item = Activator.CreateInstance(type)!;
        if (properties is not JsonElement given || given.ValueKind != JsonValueKind.Object)
            return item;
        foreach (JsonProperty property in given.EnumerateObject())
        {
            if (type.GetProperty(property.Name) is { SetMethod.IsPublic: true } member)
                member.SetValue(item, StrideValues.Convert(session, property.Value, member.PropertyType));
            else if (type.GetField(property.Name) is { IsInitOnly: false } field)
                field.SetValue(item, StrideValues.Convert(session, property.Value, field.FieldType));
            else
                throw new InvalidOperationException($"{type.Name} has no writable member '{property.Name}'.");
        }
        return item;
    }

    /// <summary>The target is either an asset (assetUrl) or a component on an entity in the open scene.</summary>
    private static (IObjectNode Root, IUndoRedoService Undo, string Target) Root(
        SessionViewModel session, JsonElement arguments)
    {
        string? Read(string name) =>
            arguments.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : null;

        if (Read("assetUrl") is { Length: > 0 } url)
        {
            AssetViewModel asset = StrideAssetOperations.FindAsset(session, url);
            return (asset.PropertyGraph?.RootNode
                    ?? throw new InvalidOperationException("Stride has no property graph for this asset."),
                session.ServiceProvider.Get<IUndoRedoService>(), asset.Url);
        }

        string entity = Read("entityName")
            ?? throw new InvalidDataException("Give either assetUrl, or entityName and componentType.");
        string component = Read("componentType")
            ?? throw new InvalidDataException("componentType is required with entityName.");
        return StrideSceneOperations.ComponentRoot(entity, component);
    }
}
