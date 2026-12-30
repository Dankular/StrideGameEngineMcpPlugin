#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Stride.Core.Assets;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Assets.Presentation.ViewModels;
using Stride.Core.Assets.Quantum;
using Stride.Core.Presentation.Services;
using Stride.Core.Quantum;
using Stride.UI;
using Stride.UI.Assets;
using Stride.UI.Controls;
using Stride.UI.Panels;

namespace StrideMcpPlugin.Editor;

/// <summary>Creates and edits UI page assets. Element specs are {type, name, properties, children}.</summary>
internal static class StrideUiOperations
{
    public static object CreatePage(SessionViewModel session, string name, string? folder, JsonElement root)
    {
        var page = new UIPageAsset();
        var designs = new List<UIElementDesign>();
        UIElement element = Build(session, root, designs, new HashSet<string>(StringComparer.Ordinal));
        page.Hierarchy.RootParts.Add(element);
        foreach (UIElementDesign design in designs)
            page.Hierarchy.Parts.Add(design);
        return StrideAssetOperations.AddAsset(session, page, name, folder);
    }

    public static object ListElements(SessionViewModel session, string pageUrl)
    {
        (_, UIPageAsset page) = Page(session, pageUrl);
        return new { url = pageUrl, roots = page.Hierarchy.RootParts.Select(Describe).ToArray() };
    }

    public static object AddElement(SessionViewModel session, string pageUrl, string parentName, JsonElement spec)
    {
        (AssetViewModel asset, UIPageAsset page) = Page(session, pageUrl);
        UIElement parent = Find(page, parentName);
        if (parent is ContentControl { Content: not null })
            throw new InvalidOperationException($"'{parentName}' already has content; add to a panel instead.");
        if (parent is not Panel and not ContentControl)
            throw new InvalidOperationException($"'{parentName}' is a {parent.GetType().Name} and cannot have children.");

        var designs = new List<UIElementDesign>();
        var names = new HashSet<string>(All(page).Select(item => item.Name).OfType<string>(), StringComparer.Ordinal);
        UIElement element = Build(session, spec, designs, names);
        var parts = new AssetPartCollection<UIElementDesign, UIElement>();
        foreach (UIElementDesign design in designs)
            parts.Add(design);

        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        using (var transaction = undo.CreateTransaction())
        {
            Graph(asset).AddPartToAsset(parts, parts[element.Id], parent, page.GetChildCount(parent));
            undo.SetName(transaction, $"Add {element.GetType().Name} to '{parentName}'");
        }
        return new { added = element.Name, parent = parentName, url = pageUrl };
    }

    public static object RemoveElement(SessionViewModel session, string pageUrl, string elementName)
    {
        (AssetViewModel asset, UIPageAsset page) = Page(session, pageUrl);
        UIElement element = Find(page, elementName);
        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        using (var transaction = undo.CreateTransaction())
        {
            Graph(asset).RemovePartFromAsset(page.Hierarchy.Parts[element.Id]);
            undo.SetName(transaction, $"Remove '{elementName}'");
        }
        return new { removed = elementName, url = pageUrl };
    }

    public static object SetProperties(SessionViewModel session, string pageUrl, string elementName, JsonElement properties)
    {
        (_, UIPageAsset page) = Page(session, pageUrl);
        UIElement element = Find(page, elementName);
        if (properties.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("properties must be an object.");
        IObjectNode node = session.AssetNodeContainer.GetOrCreateNode(element);
        IUndoRedoService undo = session.ServiceProvider.Get<IUndoRedoService>();
        using (var transaction = undo.CreateTransaction())
        {
            foreach (JsonProperty property in properties.EnumerateObject())
            {
                IMemberNode member = node.TryGetChild(property.Name)
                    ?? throw new InvalidOperationException($"{element.GetType().Name} has no editable '{property.Name}'.");
                member.Update(StrideValues.Convert(session, property.Value, member.Type));
            }
            undo.SetName(transaction, $"Edit '{elementName}'");
        }
        return new { updated = elementName, url = pageUrl };
    }

    private static (AssetViewModel, UIPageAsset) Page(SessionViewModel session, string url)
    {
        AssetViewModel asset = StrideAssetOperations.FindAsset(session, url);
        return asset.Asset is UIPageAsset page
            ? (asset, page)
            : throw new InvalidOperationException($"'{url}' is not a UI page.");
    }

    private static AssetCompositeHierarchyPropertyGraph<UIElementDesign, UIElement> Graph(AssetViewModel asset) =>
        asset.PropertyGraph as AssetCompositeHierarchyPropertyGraph<UIElementDesign, UIElement>
        ?? throw new InvalidOperationException("Stride has no hierarchy graph for this UI page.");

    private static IEnumerable<UIElement> All(UIPageAsset page) => page.Hierarchy.Parts.Values.Select(part => part.UIElement);

    private static UIElement Find(UIPageAsset page, string name)
    {
        UIElement[] matches = All(page).Where(element => element.Name == name).ToArray();
        return matches.Length == 1
            ? matches[0]
            : throw new InvalidOperationException($"{matches.Length} elements are named '{name}'; exactly one is needed.");
    }

    private static object Describe(UIElement element) => new
    {
        name = element.Name,
        type = element.GetType().Name,
        children = element switch
        {
            Panel panel => panel.Children.Select(Describe).ToArray(),
            ContentControl { Content: { } content } => new[] { Describe(content) },
            _ => Array.Empty<object>()
        }
    };

    private static UIElement Build(SessionViewModel session, JsonElement spec, List<UIElementDesign> designs, HashSet<string> names)
    {
        if (spec.ValueKind != JsonValueKind.Object || !spec.TryGetProperty("type", out JsonElement typeName))
            throw new InvalidDataException("Each element needs a type, such as Grid, StackPanel, TextBlock or Button.");
        Type type = StrideGraphPath.CreatableTypes(typeof(UIElement))
            .FirstOrDefault(item => item.Name == typeName.GetString())
            ?? throw new InvalidDataException($"Unknown UI element type '{typeName.GetString()}'. Call list_types with Stride.UI.UIElement.");
        var element = (UIElement)Activator.CreateInstance(type)!;
        element.Name = spec.TryGetProperty("name", out JsonElement name) ? name.GetString() : type.Name;
        for (int suffix = 2; !names.Add(element.Name!); suffix++)
            element.Name = $"{type.Name}{suffix}";

        if (spec.TryGetProperty("properties", out JsonElement properties) && properties.ValueKind == JsonValueKind.Object)
            foreach (JsonProperty property in properties.EnumerateObject())
            {
                var member = type.GetProperty(property.Name);
                if (member?.SetMethod?.IsPublic != true)
                    throw new InvalidOperationException($"{type.Name} has no writable '{property.Name}'.");
                member.SetValue(element, StrideValues.Convert(session, property.Value, member.PropertyType));
            }
        designs.Add(new UIElementDesign(element));

        if (!spec.TryGetProperty("children", out JsonElement children) || children.ValueKind != JsonValueKind.Array
            || children.GetArrayLength() == 0)
            return element;
        foreach (JsonElement childSpec in children.EnumerateArray())
        {
            UIElement child = Build(session, childSpec, designs, names);
            if (element is Panel panel)
                panel.Children.Add(child);
            else if (element is ContentControl { Content: null } control)
                control.Content = child;
            else
                throw new InvalidOperationException($"{type.Name} cannot take that many children.");
        }
        return element;
    }
}
