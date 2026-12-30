using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// A behaviour tree as JSON, ticked every frame. Nodes: {"sequence":[..]}, {"selector":[..]}, {"invert":node},
/// {"check":condition}, {"set":action}, {"wait":seconds}, {"value":"name","to":1},
/// {"moveTo":"Player","within":1.5} (drives the McpNavAgent on this entity).
/// </summary>
public class McpBehaviorTree : SyncScript
{
    public enum Status { Success, Failure, Running }

    public string Tree { get; set; } = "";
    public Status Last { get; private set; }
    public Dictionary<string, float> Values { get; } = new();

    private JsonElement? root;
    // Keyed by the node's position in the tree, so identical nodes keep separate timers.
    private readonly Dictionary<string, float> timers = new();
    private readonly HashSet<string> visited = new();

    public override void Update()
    {
        if (string.IsNullOrWhiteSpace(Tree))
            return;
        root ??= JsonDocument.Parse(Tree).RootElement;
        visited.Clear();
        Last = Tick(root.Value, "r");
        // A wait that was not reached this frame was interrupted, so it starts again next time.
        foreach (string key in timers.Keys.Where(key => !visited.Contains(key)).ToArray())
            timers.Remove(key);
    }

    private Status Tick(JsonElement node, string path)
    {
        if (node.TryGetProperty("sequence", out var sequence))
            return Children(sequence, path, Status.Success);
        if (node.TryGetProperty("selector", out var selector))
            return Children(selector, path, Status.Failure);
        if (node.TryGetProperty("invert", out var child))
        {
            var status = Tick(child, path + "i");
            return status == Status.Running ? status : status == Status.Success ? Status.Failure : Status.Success;
        }
        if (node.TryGetProperty("check", out var condition))
            return McpWorld.Test(Entity, Values, condition) ? Status.Success : Status.Failure;
        if (node.TryGetProperty("set", out var action))
        {
            McpWorld.Set(Entity, action);
            return Status.Success;
        }
        if (node.TryGetProperty("value", out var name))
        {
            Values[name.GetString()] = node.GetProperty("to").GetSingle();
            return Status.Success;
        }
        if (node.TryGetProperty("wait", out var seconds))
        {
            visited.Add(path);
            float waited = timers.GetValueOrDefault(path) + (float)Game.UpdateTime.Elapsed.TotalSeconds;
            if (waited < seconds.GetSingle())
            {
                timers[path] = waited;
                return Status.Running;
            }
            timers.Remove(path);
            return Status.Success;
        }
        if (node.TryGetProperty("moveTo", out var target))
            return MoveTo(McpWorld.Find(Entity, target.GetString()),
                node.TryGetProperty("within", out var within) ? within.GetSingle() : 1f);
        throw new InvalidOperationException($"Unknown behaviour tree node: {node}");
    }

    private Status Children(JsonElement nodes, string path, Status keepGoing)
    {
        int index = 0;
        foreach (var node in nodes.EnumerateArray())
        {
            var status = Tick(node, $"{path}.{index++}");
            if (status != keepGoing)
                return status;
        }
        return keepGoing;
    }

    private Status MoveTo(Entity target, float within)
    {
        var agent = Entity.Components.FirstOrDefault(c => c.GetType().Name == "McpNavAgent")
            ?? throw new InvalidOperationException("moveTo needs a McpNavAgent on this entity.");
        bool arrived = McpWorld.Distance(Entity, target) <= within;
        agent.GetType().GetProperty("Target").SetValue(agent, arrived ? null : target);
        return arrived ? Status.Success : Status.Running;
    }
}
