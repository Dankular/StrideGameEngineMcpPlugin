using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// States as JSON: [{"name":"idle","enter":[action],"transitions":[{"to":"chase","near":"Player","within":10}]}].
/// The first state is the start. A transition takes every condition it lists; "after" is seconds in the state.
/// Actions and conditions are those of McpWorld.
/// </summary>
public class McpStateMachine : SyncScript
{
    public string States { get; set; } = "[]";
    public string Current { get; private set; } = "";
    public Dictionary<string, float> Values { get; } = new();

    private JsonElement[] states;
    private float elapsed;

    public override void Update()
    {
        if (states == null)
        {
            states = JsonDocument.Parse(States).RootElement.EnumerateArray().ToArray();
            if (states.Length == 0)
                return;
            Enter(states[0]);
        }
        if (states.Length == 0)
            return;
        elapsed += (float)Game.UpdateTime.Elapsed.TotalSeconds;
        var state = states.First(s => s.GetProperty("name").GetString() == Current);
        if (!state.TryGetProperty("transitions", out var transitions))
            return;
        foreach (var transition in transitions.EnumerateArray())
        {
            if (transition.TryGetProperty("after", out var after) && elapsed < after.GetSingle())
                continue;
            if (!McpWorld.Test(Entity, Values, transition))
                continue;
            string to = transition.GetProperty("to").GetString();
            var next = states.FirstOrDefault(s => s.GetProperty("name").GetString() == to);
            if (next.ValueKind == JsonValueKind.Undefined)
                throw new InvalidOperationException($"No state named '{to}'.");
            Enter(next);
            return;
        }
    }

    private void Enter(JsonElement state)
    {
        Current = state.GetProperty("name").GetString();
        elapsed = 0;
        if (state.TryGetProperty("enter", out var actions))
            foreach (var action in actions.EnumerateArray())
                McpWorld.Set(Entity, action);
    }
}
