using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// A branching conversation as JSON: [{"id":"start","speaker":"Guard","text":"Halt.","next":"id",
/// "choices":[{"text":"I have a pass","to":"ok","requires":"pass","sets":"friendly"}]}].
/// Call Begin, then show Speaker, Text and Choices in your UI and call Choose or Continue.
/// </summary>
public class McpDialogue : SyncScript
{
    public string Nodes { get; set; } = "[]";
    public HashSet<string> Flags { get; } = new();
    public bool Active { get; private set; }
    public string Speaker { get; private set; } = "";
    public string Text { get; private set; } = "";
    public IReadOnlyList<string> Choices => available.Select(c => c.GetProperty("text").GetString()).ToList();

    private JsonElement[] nodes;
    private JsonElement current;
    private List<JsonElement> available = new();

    public override void Update()
    {
    }

    public void Begin(string id = null)
    {
        nodes ??= JsonDocument.Parse(Nodes).RootElement.EnumerateArray().ToArray();
        Show(id ?? nodes[0].GetProperty("id").GetString());
    }

    public void Choose(int index)
    {
        var choice = available[index];
        if (choice.TryGetProperty("sets", out var flag))
            Flags.Add(flag.GetString());
        Follow(choice, "to");
    }

    /// <summary>Advances a line that has no choices.</summary>
    public void Continue()
    {
        if (Active && available.Count == 0)
            Follow(current, "next");
    }

    private void Follow(JsonElement from, string property)
    {
        if (from.TryGetProperty(property, out var id))
            Show(id.GetString());
        else
        {
            Active = false;
            Speaker = Text = "";
            available.Clear();
        }
    }

    private void Show(string id)
    {
        current = nodes.FirstOrDefault(n => n.GetProperty("id").GetString() == id);
        if (current.ValueKind == JsonValueKind.Undefined)
            throw new InvalidOperationException($"No dialogue node '{id}'.");
        Speaker = current.TryGetProperty("speaker", out var speaker) ? speaker.GetString() : "";
        Text = current.GetProperty("text").GetString();
        available = current.TryGetProperty("choices", out var choices)
            ? choices.EnumerateArray()
                .Where(c => !c.TryGetProperty("requires", out var flag) || Flags.Contains(flag.GetString()))
                .ToList()
            : new List<JsonElement>();
        Active = true;
    }
}
