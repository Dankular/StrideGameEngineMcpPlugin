#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Stride.Core;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Assets.Presentation.ViewModels;
using Stride.Core.Mathematics;
using Stride.Core.Serialization;
using Stride.Engine;

namespace StrideMcpPlugin.Editor;

/// <summary>Converts between Stride values and JSON.</summary>
internal static class StrideValues
{
    private const int MaximumDepth = 5;
    private const int MaximumItems = 100;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        IncludeFields = true
    };

    public static object? Describe(object? value, int depth = 0)
    {
        switch (value)
        {
            case null:
                return null;
            case string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or decimal:
                return value;
            case float f:
                return float.IsFinite(f) ? f : f.ToString();
            case double d:
                return double.IsFinite(d) ? d : d.ToString();
            case Enum or Guid or TimeSpan:
                return value.ToString();
        }

        AttachedReference? reference = AttachedReferenceManager.GetAttachedReference(value);
        if (reference is not null)
            return new { asset = reference.Url, id = reference.Id.ToString() };
        if (depth > 0 && value is Entity entity)
            return new { entity = entity.Name };
        if (depth > 0 && value is EntityComponent component)
            return new { entity = component.Entity?.Name, component = component.GetType().Name };

        Type type = value.GetType();
        if (depth >= MaximumDepth)
            return new { type = type.Name };
        if (value is IDictionary dictionary)
            return dictionary.Keys.Cast<object>().Take(MaximumItems)
                .ToDictionary(key => key.ToString() ?? string.Empty, key => Describe(dictionary[key], depth + 1));
        if (value is IEnumerable sequence)
            return sequence.Cast<object?>().Take(MaximumItems).Select(item => Describe(item, depth + 1)).ToArray();

        var result = new Dictionary<string, object?>();
        if (!type.IsValueType)
            result["$type"] = type.Name;
        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            if (!field.IsDefined(typeof(DataMemberIgnoreAttribute), true))
                result[field.Name] = Describe(field.GetValue(value), depth + 1);
        }
        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.GetIndexParameters().Length != 0 || property.GetMethod?.IsPublic != true ||
                property.IsDefined(typeof(DataMemberIgnoreAttribute), true))
                continue;
            try
            {
                result[property.Name] = Describe(property.GetValue(value), depth + 1);
            }
            catch (TargetInvocationException)
            {
                result[property.Name] = "<unreadable>";
            }
        }
        return result;
    }

    /// <summary>JSON to a Stride value. <c>{"asset":"url"}</c> becomes a reference to that asset.</summary>
    public static object? Convert(SessionViewModel session, JsonElement value, Type targetType)
    {
        Type type = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (value.ValueKind == JsonValueKind.Null)
            return null;

        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("asset", out JsonElement url))
        {
            AssetViewModel asset = StrideAssetOperations.FindAsset(session, url.GetString() ?? string.Empty);
            return AttachedReferenceManager.CreateProxyObject(type, asset.Id, asset.Url);
        }

        try
        {
            if (type == typeof(Vector2))
                return new Vector2(Number(value, "x", 0), Number(value, "y", 1));
            if (type == typeof(Vector3))
                return new Vector3(Number(value, "x", 0), Number(value, "y", 1), Number(value, "z", 2));
            if (type == typeof(Vector4))
                return new Vector4(Number(value, "x", 0), Number(value, "y", 1), Number(value, "z", 2), Number(value, "w", 3));
            if (type == typeof(Quaternion))
                return new Quaternion(Number(value, "x", 0), Number(value, "y", 1), Number(value, "z", 2), Number(value, "w", 3));
            if (type == typeof(Color3))
                return new Color3(Number(value, "r", 0), Number(value, "g", 1), Number(value, "b", 2));
            if (type == typeof(Color4))
                return new Color4(Number(value, "r", 0), Number(value, "g", 1), Number(value, "b", 2), Number(value, "a", 3));
            if (type == typeof(Color))
                return new Color((byte)Number(value, "r", 0), (byte)Number(value, "g", 1), (byte)Number(value, "b", 2), (byte)Number(value, "a", 3));
            if (type.IsEnum)
                return value.ValueKind == JsonValueKind.String
                    ? Enum.Parse(type, value.GetString()!, ignoreCase: true)
                    : Enum.ToObject(type, value.GetInt32());
            return JsonSerializer.Deserialize(value.GetRawText(), type, JsonOptions);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or
                                          InvalidOperationException or OverflowException or NotSupportedException)
        {
            throw new InvalidDataException(
                $"Value {value.GetRawText()} cannot be converted to '{type.FullName}'. Vectors use x/y/z/w, " +
                "colors r/g/b/a, and asset references {\"asset\": \"url\"}.", exception);
        }
    }

    private static float Number(JsonElement element, string name, int index)
    {
        JsonElement value = element.ValueKind == JsonValueKind.Array && element.GetArrayLength() > index
            ? element[index]
            : element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement named)
                ? named
                : throw new InvalidDataException($"The value needs '{name}'.");
        if (!value.TryGetSingle(out float result) || !float.IsFinite(result))
            throw new InvalidDataException($"'{name}' must be a finite number.");
        return result;
    }
}
