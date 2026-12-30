#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Stride.Assets.Entities;
using Stride.Assets.Materials;
using Stride.Assets.Models;
using Stride.Core.Assets;
using Stride.Core.Assets.Analysis;
using Stride.Core.Assets.Editor.Services;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Assets.Presentation.ViewModels;
using Stride.Core.Diagnostics;
using Stride.Core.IO;
using Stride.Core.Presentation.Services;
using Stride.Core.Quantum;
using Stride.Rendering;

namespace StrideMcpPlugin.Editor;

internal static partial class StrideAssetOperations
{
    public static object AddAsset(SessionViewModel session, Asset asset, string name, string? folder)
    {
        (PackageViewModel package, string directoryPath, string url) = Target(session, name, folder);
        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        var log = new LoggerResult();
        AssetViewModel created;
        using (var transaction = undo.CreateTransaction())
        {
            DirectoryBaseViewModel directory = package.GetOrCreateAssetDirectory(directoryPath, true);
            created = package.CreateAsset(directory, new AssetItem(new UFile(url), asset), true, log);
            undo.SetName(transaction, $"Create asset '{url}'");
        }
        ThrowOnErrors(log);
        session.CheckConsistency();
        return new { created = true, id = created.Id.ToString(), url = created.Url, type = created.AssetType.Name, saved = false };
    }

    public static object CreateScene(SessionViewModel session, string name, string? folder) =>
        AddAsset(session, new SceneAsset(), name, folder);

    public static object ImportAsset(SessionViewModel session, string filePath, string? folder)
    {
        string path = Path.GetFullPath(filePath);
        if (!File.Exists(path))
            throw new FileNotFoundException($"No file at '{path}'.");
        IAssetImporter importer = AssetRegistry.FindImporterForFile(path).OrderBy(item => item.Order).FirstOrDefault()
            ?? throw new InvalidOperationException($"Stride has no importer for '{Path.GetExtension(path)}' files.");

        var log = new LoggerResult();
        AssetImporterParameters parameters = importer.GetDefaultParameters(false);
        parameters.Logger = log;
        foreach (Type type in importer.RootAssetTypes.Concat(importer.AdditionalAssetTypes))
            parameters.SelectedOutputTypes[type] = true;
        List<AssetItem> items = importer.Import(new UFile(path), parameters).ToList();
        ThrowOnErrors(log);
        if (items.Count == 0)
            throw new InvalidOperationException("The importer produced no assets from this file.");

        // Give every item a free URL in the target folder, then repair the references between them.
        var taken = new HashSet<string>(session.AllAssets.Select(asset => asset.Url), StringComparer.OrdinalIgnoreCase);
        PackageViewModel package = Target(session, "placeholder", folder).Package;
        string directoryPath = (folder ?? string.Empty).Trim('/');
        for (int i = 0; i < items.Count; i++)
        {
            AssetItem item = items[i];
            string stem = item.Location.GetFileNameWithoutExtension() ?? "Imported";
            string prefix = directoryPath.Length == 0 ? string.Empty : directoryPath + "/";
            string url = prefix + stem;
            for (int n = 2; !taken.Add(url); n++)
                url = $"{prefix}{stem} {n}";
            items[i] = new AssetItem(new UFile(url), item.Asset);
        }
        AssetAnalysis.FixAssetReferences(items);

        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        var created = new List<AssetViewModel>();
        using (var transaction = undo.CreateTransaction())
        {
            DirectoryBaseViewModel directory = package.GetOrCreateAssetDirectory(directoryPath, true);
            created.AddRange(items.Select(item => package.CreateAsset(directory, item, true, log)));
            undo.SetName(transaction, $"Import '{Path.GetFileName(path)}'");
        }
        ThrowOnErrors(log);
        session.CheckConsistency();
        return new
        {
            imported = created.Select(asset => new { url = asset.Url, type = asset.AssetType.Name }).ToArray(),
            saved = false
        };
    }

    public static object GetAssetProperties(SessionViewModel session, string url)
    {
        AssetViewModel asset = FindAsset(session, url);
        return new { url = asset.Url, type = asset.AssetType.FullName, values = StrideValues.Describe(asset.Asset) };
    }

    public static object SetAssetProperty(SessionViewModel session, string url, string propertyPath, JsonElement value)
    {
        AssetViewModel asset = FindAsset(session, url);
        IObjectNode node = asset.PropertyGraph?.RootNode
            ?? throw new InvalidOperationException("Stride has no property graph for this asset.");
        string[] names = propertyPath.Split('.');
        foreach (string name in names[..^1])
            node = node[name].Target
                ?? throw new InvalidOperationException($"'{name}' in '{propertyPath}' is null or not an object.");
        IMemberNode member = node[names[^1]];
        object? converted = StrideValues.Convert(session, value, member.Type);

        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        using (var transaction = undo.CreateTransaction())
        {
            member.Update(converted);
            undo.SetName(transaction, $"Set {propertyPath} on '{asset.Url}'");
        }
        return new { updated = true, url = asset.Url, property = propertyPath, saved = false };
    }

    public static object SetModelMaterial(SessionViewModel session, string modelUrl, string slot, string materialUrl)
    {
        AssetViewModel model = FindAsset(session, modelUrl);
        Material material = MaterialReference(session, materialUrl);
        List<(string Name, MaterialInstance Instance)> slots = model.Asset switch
        {
            ModelAsset imported => imported.Materials.Select(item => (item.Name, item.MaterialInstance)).ToList(),
            ProceduralModelAsset procedural => procedural.Type.MaterialInstances.Select(pair => (pair.Key, pair.Value)).ToList(),
            _ => throw new InvalidOperationException($"'{modelUrl}' is not a model asset.")
        };
        int index = slots.FindIndex(item => string.Equals(item.Name, slot, StringComparison.OrdinalIgnoreCase));
        if (index < 0 && int.TryParse(slot, out int number) && number >= 0 && number < slots.Count)
            index = number;
        if (index < 0)
            throw new InvalidOperationException(
                $"No material slot '{slot}'. Slots: {string.Join(", ", slots.Select(item => item.Name))}.");

        var nodes = session.AssetNodeContainer;
        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        using (var transaction = undo.CreateTransaction())
        {
            nodes.GetOrCreateNode(slots[index].Instance)[nameof(MaterialInstance.Material)].Update(material);
            undo.SetName(transaction, $"Set material '{slots[index].Name}' on '{model.Url}'");
        }
        return new { model = model.Url, slot = slots[index].Name, material = materialUrl, saved = false };
    }

    public static object MoveAsset(SessionViewModel session, string url, string? folder, string? newName)
    {
        AssetViewModel asset = FindAsset(session, url);
        string name = string.IsNullOrWhiteSpace(newName) ? asset.Name : newName;
        string directoryPath = folder is null ? asset.Directory.Path.TrimEnd('/') : folder.Trim('/');
        (PackageViewModel _, string cleanDirectory, string newUrl) = Target(session, name, directoryPath);
        PackageViewModel package = asset.Directory.Package;

        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        using (var transaction = undo.CreateTransaction())
        {
            if (folder is not null)
                asset.MoveAsset(package.Package, package.GetOrCreateAssetDirectory(cleanDirectory, true));
            if (name != asset.Name)
                asset.Name = name;
            undo.SetName(transaction, $"Move '{url}' to '{newUrl}'");
        }
        return new { moved = true, from = url, url = asset.Url, saved = false };
    }

    public static object DuplicateAsset(SessionViewModel session, string url, string newName, string? folder)
    {
        AssetViewModel source = FindAsset(session, url);
        if (source.Asset is EntityHierarchyAssetBase)
            throw new InvalidOperationException("Scenes and prefabs cannot be duplicated with this tool. Use create_prefab instead.");
        Asset copy = AssetCloner.Clone(source.Asset, AssetClonerFlags.GenerateNewIdsForIdentifiableObjects)!;
        copy.Id = AssetId.New();
        return AddAsset(session, copy, newName, folder ?? source.Directory.Path);
    }

    public static object GetAssetDependencies(SessionViewModel session, string url)
    {
        AssetViewModel asset = FindAsset(session, url);
        return new
        {
            url = asset.Url,
            references = asset.Dependencies.ReferencedAssets.Select(item => item.Url).ToArray(),
            referencedBy = asset.Dependencies.ReferencerAssets.Select(item => item.Url).ToArray()
        };
    }

    public static async Task<object> DeleteAssetAsync(SessionViewModel session, string url)
    {
        AssetViewModel asset = FindAsset(session, url);
        string[] referencers = asset.Dependencies.ReferencerAssets.Select(item => item.Url).ToArray();
        if (referencers.Length > 0)
            throw new InvalidOperationException(
                $"'{url}' is still used by: {string.Join(", ", referencers)}. Reassign those first.");
        if (!asset.CanDelete(out string message))
            throw new InvalidOperationException(message);
        if (!await session.DeleteItems(new object[] { asset }, skipConfirmation: true))
            throw new InvalidOperationException("Stride did not delete the asset.");
        return new { deleted = true, url, saved = false };
    }

    public static async Task<object> OpenAssetAsync(SessionViewModel session, string url)
    {
        AssetViewModel asset = FindAsset(session, url);
        await session.ServiceProvider.Get<IAssetEditorsManager>().OpenAssetEditorAsync(asset);
        return new { opened = asset.Url };
    }

    public static object Undo(SessionViewModel session, bool redo)
    {
        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        if (redo ? !undo.CanRedo : !undo.CanUndo)
            throw new InvalidOperationException(redo ? "There is nothing to redo." : "There is nothing to undo.");
        if (redo)
            undo.Redo();
        else
            undo.Undo();
        return new { done = redo ? "redo" : "undo" };
    }

    private static (PackageViewModel Package, string Directory, string Url) Target(
        SessionViewModel session, string name, string? folder)
    {
        ValidatePathPart(name, "name", allowSlash: false);
        string directory = (folder ?? string.Empty).Trim('/');
        if (directory.Length > 0)
            ValidatePathPart(directory, "folder", allowSlash: true);
        PackageViewModel package = session.CurrentProject
            ?? throw new InvalidOperationException("No current project is selected in Game Studio.");
        string url = directory.Length == 0 ? name : $"{directory}/{name}";
        if (session.AllAssets.Any(asset => string.Equals(asset.Url, url, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"An asset with URL '{url}' already exists.");
        return (package, directory, url);
    }

    private static void ThrowOnErrors(LoggerResult log)
    {
        if (log.HasErrors)
            throw new InvalidOperationException(
                "Stride reported errors: " + string.Join("; ", log.Messages.Select(message => message.Text)));
    }
}
