#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace StrideMcpPlugin.Editor;

/// <summary>Writes the runtime scripts shipped with the plugin into the game project.</summary>
internal static class StrideGameScripts
{
    private static readonly string[] Names = { "McpAnimationPlayer", "McpTwoBoneIk", "McpChainIk", "McpLookAt", "McpKeyframeAnimator", "McpBoneCollider", "McpRagdoll", "McpSequencer", "McpNavAgent", "McpStateMachine", "McpBehaviorTree", "McpDialogue", "McpAttributes", "McpDataTable" };

    private static void Write(string name, string path)
    {
        using Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream($"McpScripts.{name}.cs")
            ?? throw new InvalidOperationException($"The script '{name}' is missing from the plugin.");
        using FileStream destination = File.Create(path);
        source.CopyTo(destination);
    }

    public static object Install(string projectFile, string script)
    {
        string name = Names.FirstOrDefault(item => string.Equals(item, script, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Unknown script '{script}'. Use one of: {string.Join(", ", Names)}.");
        string directory = Path.Combine(Path.GetDirectoryName(projectFile)!, "McpScripts");
        string path = Path.Combine(directory, name + ".cs");
        if (File.Exists(path))
            throw new InvalidOperationException($"'{path}' already exists; it was left unchanged.");

        Directory.CreateDirectory(directory);
        Write(name, path);
        // These two share their scene actions and conditions.
        string shared = Path.Combine(directory, "McpWorld.cs");
        if (name is "McpStateMachine" or "McpBehaviorTree" && !File.Exists(shared))
            Write("McpWorld", shared);
        return new
        {
            written = path,
            component = "McpScripts." + name,
            next = "Call build_game, let Game Studio reload the game assembly, then add_component."
        };
    }
}
