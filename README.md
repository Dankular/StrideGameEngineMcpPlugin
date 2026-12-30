# Stride MCP

This project is licensed under the [MIT License](LICENSE). You may use,
modify, and redistribute it, including as one of its creators, subject to
the license terms.

Stride MCP follows the same split used by Blender integrations: an editor-side
plugin exposes a loopback TCP bridge, while a separate MCP process communicates
with AI clients over standard input/output (stdio). A .NET startup hook loads
the editor plugin into Game Studio so it can be used with different projects
without adding a reference to each game.

## Stride version

This fork targets **Stride 4.5.12-beta** and no longer builds against 4.4. The port compiles, and the IK maths
test passes on the beta. It has not been loaded in Game Studio 4.5, and the property-graph editing tests
have not been rerun on it.

## Features added in this fork

- **Assets:** import textures, models and other files; create materials and assign texture maps; read and set asset properties; move, rename, duplicate and delete; dependency listing.
- **Scenes:** create and open scenes; delete, duplicate and re-parent entities; prefabs; seeded prefab scattering; primitive models; undo, redo and save.
- **Components:** read property values; assign assets with `{"asset": "url"}`; edit nested lists and dictionaries, including particle emitters and animation clips.
- **Characters:** model info (material slots, morph targets, bones), morph target weights, attaching entities to bones, and finding entities by name or component.
- **Runtime:** animation play, cross-fade and layering, as scripts added to your game.
- **Rigging and keyframes:** two-bone IK, chain IK (no joint limits), look-at with an angle limit, and keyframes for entities, bones and morph targets. These are game scripts, not a Sequencer or Control Rig editor: add the script, then set its properties (`set_value`). Keys are JSON, for example `[{"time":0,"bone":"Head","rotation":[0,0,0]},{"time":1,"bone":"Head","rotation":[0,45,0]}]`.
- **Cutscenes:** `McpSequencer` runs timed camera cuts and script property changes (start keyframes, drop a ragdoll, play an emitter's sound). It has no timeline window.
- **Navigation:** `McpNavAgent` chases a target or patrols waypoints around static Bepu colliders. The game needs `Stride.BepuPhysics.Navigation`; later collider changes are not rebuilt.
- **AI:** `McpStateMachine`, `McpBehaviorTree` (chases with `McpNavAgent`) and `McpDialogue` (branching conversations; you draw the UI), all configured as JSON.
- **Gameplay and data:** `McpAttributes` (attributes, tags, abilities with cost and cooldown) and `McpDataTable` (rows, curves, localised strings).
- **UI:** create UI pages, then list, add, edit and remove elements.
- **Physics:** box, sphere and capsule Bepu colliders on entities, kinematic hit boxes that follow bones (`McpBoneCollider` script), and a jointed ragdoll (`McpRagdoll` script: set `Bones`, then `Active`). The game project needs `Stride.BepuPhysics`.
- **Feedback:** editor and game logs, window screenshots, start and stop the game.

**Status:** both projects compile, every MCP tool has been called against a fake editor, and the
property-graph path editing and IK maths are tested headlessly. Nothing has been run inside Game Studio yet.

## MCP capabilities

The `stride` MCP server exposes the following tools:

| Tool | What it does | Inputs and constraints |
| --- | --- | --- |
| `get_project_info` | Returns the open project name/path, solution path, and asset count. | None. |
| `list_assets` | Searches assets by name, URL, or type. | Optional `search`; `limit` 1-500 (default 100). |
| `list_scene_entities` | Lists entities in the focused open scene, including IDs, parents, transforms, and component types. | Open and focus the intended scene first. |
| `list_entity_components` | Lists component types and public properties for an entity. | Exact, unambiguous `entityName`. |
| `create_entity` | Creates a scene-root entity or a child entity. | Unique `name`; optional `parentName`. |
| `rename_entity` | Renames an entity. | Exact `entityName`; unique `newName`. |
| `set_entity_transform` | Changes local position, rotation, and/or scale. | Entity name plus any position/rotation/scale axes. Rotation uses Euler degrees; if one rotation axis is supplied, other omitted axes become zero. Omitted position/scale axes stay unchanged. |
| `add_component` | Adds a Stride component to an entity. | Component type must be loaded, concrete, and have a public parameterless constructor. Use a fully-qualified name if ambiguous. |
| `set_component_property` | Changes a public writable component property. | Entity, component type, property name, and a JSON value. Vectors use `{ "x": 0, "y": 0, "z": 0 }`; quaternions also need `w`. |
| `remove_component` | Removes a component from an entity. | Entity and component type. The required `TransformComponent` cannot be removed. |
| `delete_entity` | Deletes an entity and all of its children. | Entity name. |
| `save_scene` | Saves all unsaved changes in the Game Studio session. | None. |
| `create_material` | Creates a material asset. | Name; optional folder and diffuse texture URL. |
| `assign_texture` | Assigns a texture asset to a material slot. | Material URL, texture URL, slot: diffuse, normal, glossiness, metalness or emissive. |
| `import_asset` | Imports a texture, model, sound or other file. | File path; optional folder. |
| `get_asset_properties / set_asset_property` | Reads or sets asset properties. | URL; member path and value. |
| `set_model_material / set_entity_material` | Puts a material on a model asset or one entity. | Model URL or entity, slot, material URL. |
| `get_component_properties` | Reads component property values. | Entity and component type. |
| `move_asset / duplicate_asset / delete_asset` | Moves, renames, copies or deletes assets. | URL. Delete refuses assets still in use. |
| `get_asset_dependencies` | Lists references in both directions. | URL. |
| `create_scene / open_asset` | Creates a scene; opens an asset editor. | Name or URL. |
| `set_entity_parent / duplicate_entity` | Re-parents or copies an entity with its children. | Entity names. |
| `create_prefab / instantiate_prefab` | Makes and places prefabs. | Entity name or prefab URL. |
| `undo / redo` | Steps through editor history. | None. |
| `read_logs` | Reads recent editor and game log messages. | Optional limit and level. |
| `capture_screenshot` | Returns an image of the Game Studio window. | None. |
| `run_game / stop_game` | Starts and stops the last built game. | Optional configuration. |
| `list_types` | Lists creatable types and their members. | Base type. |
| `set_value / add_item / remove_item` | Edits nested values, lists and dictionaries, such as particle emitters and animations. | Asset URL or entity and component; member path. |
| `create_procedural_model` | Creates a primitive model asset. | Shape and name. |
| `scatter_prefab` | Places many prefab instances, seeded random. | Prefab URL, count, area. |
| `create_ui_page`, `list_ui_elements` | Creates a UI page from an element tree, or lists one. | Element spec: `type`, `name`, `properties`, `children`. |
| `add_ui_element`, `set_ui_element`, `remove_ui_element` | Edits a UI page. | Element names; show the page with a `UIComponent`. |
| `add_collider`, `add_bone_collider` | Adds a Bepu collider to an entity or a bone. | `box`, `sphere` or `capsule`. |
| `add_game_script` | Writes an animation, IK, look-at, keyframe, bone collider, ragdoll, sequencer, nav agent, AI, gameplay or data table script into the game project. | Script name. Build the game, then `add_component`. |
| `build_game` | Runs `dotnet build` for the current Stride project. | `configuration`: `Debug` or `Release` (default `Debug`). Returns exit code and build output; times out after 10 minutes. |
| `execute_script` | Compiles and runs C# inside Game Studio with access to `Session`. | C# `script` up to 128 KiB. Arbitrary code; see security warning below. |

For AI tool selection, step-by-step workflows, and safety requirements, see
[the Stride MCP guide for AI assistants](STRIDE-MCP-GUIDE.md).

### Scene editing workflow

Open and focus the intended scene in Game Studio, call `list_scene_entities`,
then inspect the target with `list_entity_components` before changing a
component. Each scene change requires approval in Game Studio and uses Stride's
undo/redo transactions where supported. Verify changes by listing the scene
again. Changes remain unsaved until `save_scene` or a save in Game Studio.

To include changes in a build, call `save_scene` first. Then call
`build_game` and approve the selected project/configuration in Game Studio.
The build does not save the scene automatically.

### Script safety

`execute_script` is a last resort when a dedicated tool cannot accomplish the
task. Every script is shown in full and requires approval in Game Studio.
Approved code is **not sandboxed**: it runs as the current Windows user and can
access files, processes, and the network, or hang/crash the editor. Use
`await OnUiThreadAsync(() => ...)` for APIs that require Game Studio's UI
thread.

OpenCode's global `opencode.json` is configured to load this guide
automatically. Restart OpenCode after changing its configuration.

The editor bridge listens only on `127.0.0.1:9877`. The port differs from the
common Blender MCP port so both integrations can run at the same time.

Asset edits remain unsaved until `save_scene` or a save in Game Studio.
Save before building if the build must include those changes. To assign an asset to a component property, pass `{"asset": "url"}` as the
value. These tools have been compiled but not yet exercised inside Game Studio.

## Build

```powershell
dotnet build .\StrideMcpPlugin.Editor.csproj -p:OutDir=.\bin\Debug\net10.0-windows-opencode-entities\
dotnet build .\StrideMcpBootstrap\StrideMcpBootstrap.csproj -p:OutDir=.\StrideMcpBootstrap\bin\Debug\net10.0-opencode-msbuild-fix\
dotnet build .\StrideMcpServer\StrideMcpServer.csproj -p:OutDir=.\StrideMcpServer\bin\Debug\net10.0-opencode-entities\
```

## Launch Game Studio with the plugin

Close any already-running Game Studio instance, then launch it through the
workspace script so the startup hook and plugin assembly are loaded:

```powershell
.\Start-StrideWithMcp.ps1 `
  -GameStudioPath "C:\path\to\Stride.GameStudio.exe" `
  -SolutionPath "C:\path\to\game.slnx"
```

The script builds the editor plugin and startup hook into dedicated output
folders, then starts Game Studio with the supplied solution. After stopping
OpenCode, build the MCP server separately using the command in the Build
section, then restart OpenCode. The script does not modify the Stride NuGet
package or the game project. The MCP client configuration is in
`.vscode\mcp.json`.

## OpenCode

The global OpenCode configuration at
`%USERPROFILE%\.config\opencode\opencode.json` registers this MCP server.
The configuration launches `StrideMcpServer.dll`; Game Studio must separately
be started with `Start-StrideWithMcp.ps1` so the editor-side bridge is active.
If OpenCode was already running when its configuration changed, restart it and
confirm that the `stride` MCP server is enabled.

The configured instruction entry is:

```json
"instructions": [
  "D:\\Documentos\\StrideMcpPlugin\\STRIDE-MCP-GUIDE.md"
]
```

If you move the plugin folder, update this absolute path. The guide tells the
model to use these instructions only when Stride and its MCP server are
relevant.

### Game Studio startup: MSBuild compatibility

The plugin's Roslyn dependencies include MSBuild assemblies for IDE/project
workspace support. The startup hook deliberately does not resolve any
`Microsoft.Build.*` assembly from the plugin's dependency graph: Stride must
select the MSBuild toolset from the installed .NET SDK itself. If Game Studio
reports an `IEventSource5` `TypeLoadException`, close it and restart with the
updated launcher/plugin. This commonly happens when the plugin's MSBuild 17
dependency is loaded before the .NET 10 SDK's MSBuild 18; both assemblies
report assembly version `15.1.0.0`, so the exception can misleadingly look
like an SDK installation problem. Confirm `dotnet --list-sdks` includes a
.NET 10 SDK; the plugin must not replace the SDK's MSBuild assemblies.

## VS Code MCP configuration

The workspace `.vscode\mcp.json` starts the stdio MCP server. Start Game Studio
with the script above, then use the MCP tools to query that live editor session.
Only one Stride Game Studio session can use the fixed bridge port at a time.

The read-only inspection tools do not require confirmation. Scene changes,
builds, and script execution require explicit approval in Game Studio for
every call.
