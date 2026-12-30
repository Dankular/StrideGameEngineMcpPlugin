#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Stride.Assets.Materials;
using Stride.Assets.Textures;
using Stride.Core.Assets;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Assets.Presentation.ViewModels;
using Stride.Core.Diagnostics;
using Stride.Core.IO;
using Stride.Core.Mathematics;
using Stride.Core.Presentation.Services;
using Stride.Core.Serialization;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace StrideMcpPlugin.Editor;

internal static partial class StrideAssetOperations
{
    private const string Slots = "diffuse, normal, glossiness, metalness, emissive";

    public static async Task<object> SaveSessionAsync(SessionViewModel session)
    {
        if (!await session.SaveSessionAsync())
            throw new InvalidOperationException("Stride reported that the save failed. Check the Game Studio log.");
        return new { saved = true };
    }

    public static object CreateMaterial(SessionViewModel session, string name, string? folder, string? diffuseTexture)
    {
        ValidatePathPart(name, "name", allowSlash: false);
        folder = (folder ?? string.Empty).Trim('/');
        if (folder.Length > 0)
            ValidatePathPart(folder, "folder", allowSlash: true);

        PackageViewModel package = session.CurrentProject
            ?? throw new InvalidOperationException("No current project is selected in Game Studio.");
        string url = folder.Length == 0 ? name : $"{folder}/{name}";
        if (session.AllAssets.Any(asset => string.Equals(asset.Url, url, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"An asset with URL '{url}' already exists.");

        var material = new MaterialAsset();
        material.Attributes.Diffuse = new MaterialDiffuseMapFeature(
            string.IsNullOrWhiteSpace(diffuseTexture)
                ? new ComputeColor(Color4.White)
                : new ComputeTextureColor(TextureReference(FindTexture(session, diffuseTexture))));
        material.Attributes.DiffuseModel = new MaterialDiffuseLambertModelFeature();

        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        var log = new LoggerResult();
        AssetViewModel created;
        using (var transaction = undo.CreateTransaction())
        {
            DirectoryBaseViewModel directory = package.GetOrCreateAssetDirectory(folder, true);
            created = package.CreateAsset(directory, new AssetItem(new UFile(url), material), true, log);
            undo.SetName(transaction, $"Create material '{url}'");
        }

        if (log.HasErrors)
            throw new InvalidOperationException(
                "Material creation reported errors: " + string.Join("; ", log.Messages.Select(m => m.Text)));
        session.CheckConsistency();
        return new { created = true, id = created.Id.ToString(), url = created.Url, saved = false };
    }

    public static object AssignTexture(SessionViewModel session, string materialUrl, string textureUrl, string slot)
    {
        AssetViewModel material = FindAsset(session, materialUrl, typeof(MaterialAsset));
        Texture texture = TextureReference(FindTexture(session, textureUrl));
        var attributes = ((MaterialAsset)material.Asset).Attributes;
        var root = material.PropertyGraph?.RootNode
            ?? throw new InvalidOperationException("Stride has no property graph for this material.");
        var node = root[nameof(MaterialAsset.Attributes)].Target
            ?? throw new InvalidOperationException("The material has no attributes node.");

        ComputeTextureColor Color() => new(texture);
        ComputeTextureScalar Scalar() => new(texture, TextureCoordinate.Texcoord0, Vector2.One, Vector2.Zero);

        // Each slot is a feature, plus the shading model it needs to have any visible effect.
        (string Member, object Feature, string? ModelMember, object? Model) change = slot.Trim().ToLowerInvariant() switch
        {
            "diffuse" => (nameof(MaterialAttributes.Diffuse), new MaterialDiffuseMapFeature(Color()),
                nameof(MaterialAttributes.DiffuseModel),
                attributes.DiffuseModel is null ? new MaterialDiffuseLambertModelFeature() : null),
            "normal" => (nameof(MaterialAttributes.Surface), new MaterialNormalMapFeature(Color()), null, null),
            "glossiness" => (nameof(MaterialAttributes.MicroSurface), new MaterialGlossinessMapFeature(Scalar()), null, null),
            "metalness" => (nameof(MaterialAttributes.Specular), new MaterialMetalnessMapFeature(Scalar()),
                nameof(MaterialAttributes.SpecularModel),
                attributes.SpecularModel is null ? new MaterialSpecularMicrofacetModelFeature() : null),
            "emissive" => (nameof(MaterialAttributes.Emissive), new MaterialEmissiveMapFeature(Color()), null, null),
            _ => throw new InvalidDataException($"Unknown texture slot '{slot}'. Use one of: {Slots}.")
        };

        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        using (var transaction = undo.CreateTransaction())
        {
            node[change.Member].Update(change.Feature);
            if (change.ModelMember is not null && change.Model is not null)
                node[change.ModelMember].Update(change.Model);
            undo.SetName(transaction, $"Assign {slot} texture to '{material.Url}'");
        }

        return new { assigned = true, material = material.Url, texture = textureUrl, slot, saved = false };
    }

    private static AssetViewModel FindTexture(SessionViewModel session, string url) =>
        FindAsset(session, url, typeof(TextureAsset));

    public static AssetViewModel FindAsset(SessionViewModel session, string url, Type? assetType = null)
    {
        AssetViewModel asset = session.AllAssets.FirstOrDefault(candidate =>
                string.Equals(candidate.Url, url, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No asset with URL '{url}'. Use list_assets to find it.");
        if (assetType is not null && !assetType.IsAssignableFrom(asset.AssetType))
            throw new InvalidOperationException(
                $"Asset '{url}' is a {asset.AssetType.Name}, not a {assetType.Name}.");
        return asset;
    }

    public static Material MaterialReference(SessionViewModel session, string url)
    {
        AssetViewModel asset = FindAsset(session, url, typeof(MaterialAsset));
        return AttachedReferenceManager.CreateProxyObject<Material>(asset.Id, asset.Url);
    }

    private static Texture TextureReference(AssetViewModel texture) =>
        AttachedReferenceManager.CreateProxyObject<Texture>(texture.Id, texture.Url);

    private static void ValidatePathPart(string value, string parameter, bool allowSlash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameter);
        bool Bad(char c) => char.IsControl(c) || "\\:*?\"<>|".Contains(c) || (!allowSlash && c == '/');
        if (value.Length > 128 || value.Any(Bad) || value.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException($"'{parameter}' is not a valid asset {parameter}.");
    }
}
