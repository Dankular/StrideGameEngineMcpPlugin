using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// Attributes, tags and abilities. Attributes: {"health":{"value":100,"max":100,"regen":1}}.
/// Abilities: {"dash":{"cost":{"stamina":20},"cooldown":2,"requires":["armed"],"blocked":["stunned"],
/// "self":[effect],"target":[effect]}}. An effect is {"attribute":"health","add":-10} and/or
/// {"tag":"stunned","seconds":2}; "seconds" with "attribute" spreads the change over that time.
/// </summary>
public class McpAttributes : SyncScript
{
    public string Attributes { get; set; } = "{}";
    public string Abilities { get; set; } = "{}";
    /// <summary>Permanent tags, separated by commas.</summary>
    public string Tags { get; set; } = "";

    /// <summary>Raised with the name and new value: the place to hook sounds, effects and UI.</summary>
    public event Action<string, float> Changed;

    private sealed class Stat { public float Value, Min, Max = float.MaxValue, Regen; }
    private sealed class Timed { public string Attribute, Tag; public float PerSecond, Left; }

    private Dictionary<string, Stat> stats;
    private JsonElement abilities;
    private readonly HashSet<string> tags = new();
    private readonly List<Timed> timed = new();
    private readonly Dictionary<string, float> cooldowns = new();

    public override void Start() => Load();

    public override void Update()
    {
        Load();
        float dt = (float)Game.UpdateTime.Elapsed.TotalSeconds;
        foreach (var (name, stat) in stats)
            if (stat.Regen != 0)
                Change(name, stat.Regen * dt);
        foreach (var effect in timed.ToArray())
        {
            float step = Math.Min(dt, effect.Left);
            if (effect.Attribute != null)
                Change(effect.Attribute, effect.PerSecond * step);
            effect.Left -= step;
            if (effect.Left <= 0)
                timed.Remove(effect);
        }
        foreach (string name in cooldowns.Keys.ToArray())
            if ((cooldowns[name] -= dt) <= 0)
                cooldowns.Remove(name);
    }

    public float Get(string attribute) => Find(attribute).Value;

    public bool HasTag(string tag)
    {
        Load();
        return tags.Contains(tag) || timed.Any(effect => effect.Tag == tag);
    }

    public void AddTag(string tag)
    {
        Load();
        tags.Add(tag);
    }

    public void RemoveTag(string tag)
    {
        Load();
        tags.Remove(tag);
        timed.RemoveAll(effect => effect.Tag == tag);
    }

    public void Apply(JsonElement effect)
    {
        Load();
        float seconds = effect.TryGetProperty("seconds", out var s) ? s.GetSingle() : 0;
        if (effect.TryGetProperty("attribute", out var attribute))
        {
            float add = effect.GetProperty("add").GetSingle();
            Find(attribute.GetString());
            if (seconds > 0)
                timed.Add(new Timed { Attribute = attribute.GetString(), PerSecond = add / seconds, Left = seconds });
            else
                Change(attribute.GetString(), add);
        }
        if (effect.TryGetProperty("tag", out var tag))
        {
            if (seconds > 0)
                timed.Add(new Timed { Tag = tag.GetString(), Left = seconds });
            else
                tags.Add(tag.GetString());
        }
    }

    /// <summary>Pays the cost and applies the effects, or returns false and changes nothing.</summary>
    public bool TryActivate(string ability, McpAttributes target = null)
    {
        Load();
        if (!abilities.TryGetProperty(ability, out var data))
            throw new InvalidOperationException($"No ability named '{ability}'.");
        if (cooldowns.ContainsKey(ability)
            || Names(data, "requires").Any(tag => !HasTag(tag))
            || Names(data, "blocked").Any(HasTag))
            return false;
        var costs = data.TryGetProperty("cost", out var cost) ? cost.EnumerateObject().ToArray() : Array.Empty<JsonProperty>();
        if (costs.Any(c => Get(c.Name) < c.Value.GetSingle()))
            return false;
        if (data.TryGetProperty("target", out var onTarget) && target == null)
            return false;

        foreach (var c in costs)
            Change(c.Name, -c.Value.GetSingle());
        if (data.TryGetProperty("cooldown", out var cooldown))
            cooldowns[ability] = cooldown.GetSingle();
        if (data.TryGetProperty("self", out var onSelf))
            foreach (var effect in onSelf.EnumerateArray())
                Apply(effect);
        if (onTarget.ValueKind == JsonValueKind.Array)
            foreach (var effect in onTarget.EnumerateArray())
                target.Apply(effect);
        return true;
    }

    private static IEnumerable<string> Names(JsonElement data, string property) =>
        data.TryGetProperty(property, out var list) ? list.EnumerateArray().Select(i => i.GetString()) : Enumerable.Empty<string>();

    private Stat Find(string attribute)
    {
        Load();
        return stats.TryGetValue(attribute, out var stat) ? stat : throw new InvalidOperationException($"No attribute '{attribute}'.");
    }

    private void Change(string attribute, float amount)
    {
        var stat = Find(attribute);
        float value = Math.Clamp(stat.Value + amount, stat.Min, stat.Max);
        if (value == stat.Value)
            return;
        stat.Value = value;
        Changed?.Invoke(attribute, value);
    }

    private void Load()
    {
        if (stats != null)
            return;
        stats = JsonDocument.Parse(Attributes).RootElement.EnumerateObject().ToDictionary(p => p.Name, p =>
        {
            float Read(string name, float fallback) => p.Value.TryGetProperty(name, out var v) ? v.GetSingle() : fallback;
            return new Stat { Value = Read("value", 0), Min = Read("min", 0), Max = Read("max", float.MaxValue), Regen = Read("regen", 0) };
        });
        abilities = JsonDocument.Parse(Abilities).RootElement;
        foreach (string tag in Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            tags.Add(tag);
    }
}
