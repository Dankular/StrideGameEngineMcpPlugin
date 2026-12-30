#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Stride.Core.Quantum;
using Stride.Core.Reflection;

namespace StrideMcpPlugin.Editor;

/// <summary>
/// Walks a Quantum property graph with paths such as <c>ParticleSystem.Emitters[0].Spawners</c>,
/// so nested objects, lists and dictionaries can be edited through undo/redo.
/// </summary>
internal static class StrideGraphPath
{
    private static readonly Regex Segment = new(@"^(?<name>\w+)(\[(?<key>[^\]]+)\])*$", RegexOptions.Compiled);

    /// <summary>The object or collection node at the end of the path.</summary>
    public static IObjectNode Resolve(IObjectNode root, string path)
    {
        IObjectNode node = root;
        foreach (string part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            Match match = Parse(part);
            node = node[match.Groups["name"].Value].Target ?? throw Missing(part);
            foreach (Capture key in match.Groups["key"].Captures)
                node = node.IndexedTarget(Index(node, key.Value)) ?? throw Missing(part);
        }
        return node;
    }

    /// <summary>Sets the member or collection item named by the last segment of the path.</summary>
    public static void Set(IObjectNode root, string path, Func<Type, object?> convert)
    {
        int dot = path.LastIndexOf('.');
        IObjectNode owner = dot < 0 ? root : Resolve(root, path[..dot]);
        Match match = Parse(path[(dot + 1)..]);
        string name = match.Groups["name"].Value;
        CaptureCollection keys = match.Groups["key"].Captures;

        if (keys.Count == 0)
        {
            IMemberNode member = owner[name];
            member.Update(convert(member.Type));
            return;
        }

        IObjectNode collection = owner[name].Target ?? throw Missing(name);
        for (int i = 0; i < keys.Count - 1; i++)
            collection = collection.IndexedTarget(Index(collection, keys[i].Value)) ?? throw Missing(name);
        collection.Update(convert(ItemType(collection)), Index(collection, keys[keys.Count - 1].Value));
    }

    public static Type ItemType(IObjectNode collection) => collection.Descriptor switch
    {
        DictionaryDescriptor dictionary => dictionary.ValueType,
        CollectionDescriptor list => list.ElementType,
        _ => throw new InvalidOperationException($"'{collection.Type.Name}' is not a list or dictionary.")
    };

    public static void Add(IObjectNode collection, object item, string? key)
    {
        _ = ItemType(collection);
        if (collection.Descriptor is DictionaryDescriptor)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidDataException("A key is required to add to a dictionary.");
            collection.Add(item, Index(collection, key));
        }
        else
        {
            collection.Add(item);
        }
    }

    public static void Remove(IObjectNode collection, string key)
    {
        _ = ItemType(collection);
        NodeIndex index = Index(collection, key);
        collection.Remove(collection.Retrieve(index)!, index);
    }

    /// <summary>Concrete types that can be created for a slot of the given base type.</summary>
    public static Type[] CreatableTypes(Type baseType) => AllTypes()
        .Where(type => baseType.IsAssignableFrom(type) && type.IsPublic && !type.IsAbstract &&
                       !type.ContainsGenericParameters &&
                       (type.IsValueType || type.GetConstructor(Type.EmptyTypes) is not null))
        .OrderBy(type => type.Name)
        .ToArray();

    public static Type FindType(string name)
    {
        Type[] matches = AllTypes()
            .Where(type => type.FullName == name || type.Name == name)
            .Where(type => type.IsPublic)
            .ToArray();
        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException($"No loaded type is named '{name}'."),
            _ => throw new InvalidOperationException(
                $"'{name}' is ambiguous: {string.Join(", ", matches.Select(type => type.FullName))}.")
        };
    }

    private static IEnumerable<Type> AllTypes() => AppDomain.CurrentDomain.GetAssemblies()
        .Where(assembly => !assembly.IsDynamic && assembly.GetName().Name?.StartsWith("System") != true)
        .SelectMany(assembly =>
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                return exception.Types.OfType<Type>().ToArray();
            }
        });

    private static Match Parse(string part)
    {
        Match match = Segment.Match(part);
        return match.Success ? match : throw new InvalidDataException($"'{part}' is not a valid path segment.");
    }

    private static NodeIndex Index(IObjectNode collection, string key)
    {
        if (collection.Descriptor is DictionaryDescriptor dictionary)
            return new NodeIndex(dictionary.KeyType.IsEnum
                ? Enum.Parse(dictionary.KeyType, key, ignoreCase: true)
                : Convert.ChangeType(key, dictionary.KeyType));
        return int.TryParse(key, out int number) && number >= 0
            ? new NodeIndex(number)
            : throw new InvalidDataException($"'{key}' is not a list index.");
    }

    private static InvalidOperationException Missing(string part) =>
        new($"'{part}' is null or does not exist on this object.");
}
