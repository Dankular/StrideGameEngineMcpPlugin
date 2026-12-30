using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Core.Mathematics;
using Stride.Engine;

namespace McpScripts;

/// <summary>Scene lookups and actions used by the state machine and behaviour tree.</summary>
public static class McpWorld
{
    public static Entity Find(Entity from, string name)
    {
        var pending = new Stack<Entity>(from.Scene.Entities);
        while (pending.Count > 0)
        {
            var entity = pending.Pop();
            if (entity.Name == name)
                return entity;
            foreach (var child in entity.Transform.Children)
                pending.Push(child.Entity);
        }
        throw new InvalidOperationException($"No entity named '{name}' in this scene.");
    }

    public static float Distance(Entity a, Entity b) =>
        Vector3.Distance(a.Transform.WorldMatrix.TranslationVector, b.Transform.WorldMatrix.TranslationVector);

    /// <summary>{"entity":"Door","component":"McpKeyframeAnimator","properties":{"Playing":true}}; entity defaults to self.</summary>
    public static void Set(Entity self, JsonElement action)
    {
        var entity = action.TryGetProperty("entity", out var name) ? Find(self, name.GetString()) : self;
        string type = action.GetProperty("component").GetString();
        var component = entity.Components.FirstOrDefault(c => c.GetType().Name == type)
            ?? throw new InvalidOperationException($"'{entity.Name}' has no {type}.");
        foreach (var setting in action.GetProperty("properties").EnumerateObject())
        {
            var property = component.GetType().GetProperty(setting.Name)
                ?? throw new InvalidOperationException($"{type} has no '{setting.Name}'.");
            property.SetValue(component, property.PropertyType == typeof(Entity)
                ? Find(self, setting.Value.GetString())
                : setting.Value.Deserialize(property.PropertyType));
        }
    }

    /// <summary>
    /// {"flag":"alerted"}, {"near":"Player","within":10} or {"attribute":"health","below":20}; add "not":true to invert.
    /// </summary>
    public static bool Test(Entity self, IReadOnlyDictionary<string, float> values, JsonElement condition)
    {
        bool result = true;
        if (condition.TryGetProperty("flag", out var flag))
            result = values.TryGetValue(flag.GetString(), out float v) && v != 0;
        if (result && condition.TryGetProperty("near", out var near))
            result = Distance(self, Find(self, near.GetString())) <= condition.GetProperty("within").GetSingle();
        if (result && condition.TryGetProperty("attribute", out var attribute))
        {
            float value = Attribute(self, attribute.GetString());
            result = (!condition.TryGetProperty("below", out var below) || value < below.GetSingle())
                && (!condition.TryGetProperty("above", out var above) || value > above.GetSingle());
        }
        return condition.TryGetProperty("not", out var not) && not.GetBoolean() ? !result : result;
    }

    // Reflection keeps McpAttributes optional.
    private static float Attribute(Entity self, string name)
    {
        var component = self.Components.FirstOrDefault(c => c.GetType().Name == "McpAttributes")
            ?? throw new InvalidOperationException($"'{self.Name}' has no McpAttributes.");
        return (float)component.GetType().GetMethod("Get").Invoke(component, new object[] { name });
    }
}
