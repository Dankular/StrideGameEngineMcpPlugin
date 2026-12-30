#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace StrideMcpPlugin.Editor;

/// <summary>Writes the runtime scripts shipped with the plugin into the game project.</summary>
internal static class StrideGameScripts
{
    private static readonly string[] Names = { "McpAnimationPlayer", "McpTwoBoneIk", "McpChainIk", "McpLookAt", "McpKeyframeAnimator", "McpBoneCollider", "McpRagdoll", "McpSequencer", "McpNavAgent" };

    public static object Install(string projectFile, string script)
    {
        string name = Names.FirstOrDefault(item => string.Equals(item, script, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Unknown script '{script}'. Use one of: {string.Join(", ", Names)}.");
        string directory = Path.Combine(Path.GetDirectoryName(projectFile)!, "McpScripts");
        string path = Path.Combine(directory, name + ".cs");
        if (File.Exists(path))
            throw new InvalidOperationException($"'{path}' already exists; it was left unchanged.");

        using Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream($"McpScripts.{name}.cs")
            ?? throw new InvalidOperationException($"The script '{name}' is missing from the plugin.");
        Directory.CreateDirectory(directory);
        using (FileStream destination = File.Create(path))
            source.CopyTo(destination);
        return new
        {
            written = path,
            component = "McpScripts." + name,
            next = "Call build_game, let Game Studio reload the game assembly, then add_component."
        };
    }
}
