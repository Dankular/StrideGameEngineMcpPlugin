using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

[McpServerToolType]
public sealed class StrideEditorTools(StrideBridgeClient bridge)
{
    [McpServerTool, Description("Import a texture, model, sound or other file as Stride assets. Game Studio asks for approval.")]
    public Task<string> ImportAsset(
        [Description("Full path of the file on the Game Studio machine.")] string filePath,
        [Description("Asset folder, such as Models/Props.")] string? folder = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("import_asset", new { filePath, folder }, cancellationToken);

    [McpServerTool, Description("Read the property values of an asset.")]
    public Task<string> GetAssetProperties(
        [Description("Asset URL as returned by list_assets.")] string url,
        CancellationToken cancellationToken = default) =>
        SendAsync("get_asset_properties", new { url }, cancellationToken);

    [McpServerTool, Description("Set one property of an asset. Game Studio asks for approval.")]
    public Task<string> SetAssetProperty(
        [Description("Asset URL as returned by list_assets.")] string url,
        [Description("Dot-separated member path, such as Attributes.CullMode.")] string propertyPath,
        [Description("New value. Reference another asset with {\"asset\":\"url\"}.")] JsonElement value,
        CancellationToken cancellationToken = default) =>
        SendAsync("set_asset_property", new { url, propertyPath, value }, cancellationToken);

    [McpServerTool, Description("Set the material in one slot of a model asset. Game Studio asks for approval.")]
    public Task<string> SetModelMaterial(
        [Description("Model asset URL.")] string modelUrl,
        [Description("Slot name or zero-based index.")] string slot,
        [Description("Material asset URL.")] string materialUrl,
        CancellationToken cancellationToken = default) =>
        SendAsync("set_model_material", new { modelUrl, slot, materialUrl }, cancellationToken);

    [McpServerTool, Description("Override a material on one entity with a ModelComponent. Game Studio asks for approval.")]
    public Task<string> SetEntityMaterial(
        [Description("Exact entity name.")] string entityName,
        [Description("Zero-based material slot.")] int index = 0,
        [Description("Material asset URL; omit to remove the override.")] string? materialUrl = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("set_entity_material", new { entityName, index, materialUrl }, cancellationToken);

    [McpServerTool, Description("Read the property values of an entity component.")]
    public Task<string> GetComponentProperties(
        [Description("Exact entity name.")] string entityName,
        [Description("Component type name.")] string componentType,
        CancellationToken cancellationToken = default) =>
        SendAsync("get_component_properties", new { entityName, componentType }, cancellationToken);

    [McpServerTool, Description("Create a UI page asset. Show it with a UIComponent whose Page is this asset. Game Studio asks for approval.")]
    public Task<string> CreateUiPage(
        [Description("Asset name.")] string name,
        [Description("Element tree {type, name, properties, children}; types such as Grid, StackPanel, TextBlock, Button, Slider.")] JsonElement root,
        [Description("Asset folder.")] string? folder = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("create_ui_page", new { name, root, folder }, cancellationToken);

    [McpServerTool, Description("List the element tree of a UI page.")]
    public Task<string> ListUiElements(
        [Description("UI page asset URL.")] string pageUrl,
        CancellationToken cancellationToken = default) =>
        SendAsync("list_ui_elements", new { pageUrl }, cancellationToken);

    [McpServerTool, Description("Add an element (and its children) under a panel or empty content control. Game Studio asks for approval.")]
    public Task<string> AddUiElement(
        [Description("UI page asset URL.")] string pageUrl,
        [Description("Name of the parent element.")] string parentName,
        [Description("Element tree {type, name, properties, children}.")] JsonElement element,
        CancellationToken cancellationToken = default) =>
        SendAsync("add_ui_element", new { pageUrl, parentName, element }, cancellationToken);

    [McpServerTool, Description("Remove a UI element and its children. Game Studio asks for approval.")]
    public Task<string> RemoveUiElement(
        [Description("UI page asset URL.")] string pageUrl,
        [Description("Element name.")] string elementName,
        CancellationToken cancellationToken = default) =>
        SendAsync("remove_ui_element", new { pageUrl, elementName }, cancellationToken);

    [McpServerTool, Description("Set properties on a UI element, such as Text, Margin or Width. Game Studio asks for approval.")]
    public Task<string> SetUiElement(
        [Description("UI page asset URL.")] string pageUrl,
        [Description("Element name.")] string elementName,
        [Description("Object of property name to value.")] JsonElement properties,
        CancellationToken cancellationToken = default) =>
        SendAsync("set_ui_element", new { pageUrl, elementName, properties }, cancellationToken);

    [McpServerTool, Description("Add a Bepu collider to an entity. The game needs Stride.BepuPhysics. Game Studio asks for approval.")]
    public Task<string> AddCollider(
        [Description("Exact entity name.")] string entityName,
        [Description("box, sphere or capsule.")] string shape,
        [Description("Box width, or radius for sphere and capsule.")] float x = 1f,
        [Description("Box height, or capsule length.")] float y = 1f,
        [Description("Box depth.")] float z = 1f,
        [Description("static, dynamic or kinematic.")] string body = "static",
        CancellationToken cancellationToken = default) =>
        SendAsync("add_collider", new { entityName, shape, x, y, z, body }, cancellationToken);

    [McpServerTool, Description("Add a kinematic hit box that follows a bone. First add_game_script McpBoneCollider and build_game. Game Studio asks for approval.")]
    public Task<string> AddBoneCollider(
        [Description("Entity with the skinned model.")] string targetEntity,
        [Description("Bone name from get_model_info.")] string boneName,
        [Description("box, sphere or capsule.")] string shape,
        [Description("Box width, or radius.")] float x = 0.1f,
        [Description("Box height, or capsule length.")] float y = 0.1f,
        [Description("Box depth.")] float z = 0.1f,
        float offsetX = 0f, float offsetY = 0f, float offsetZ = 0f,
        CancellationToken cancellationToken = default) =>
        SendAsync("add_bone_collider", new { targetEntity, boneName, shape, x, y, z, offsetX, offsetY, offsetZ }, cancellationToken);

    [McpServerTool, Description("List a model asset's material slots, morph targets (blend shapes) and skeleton bones.")]
    public Task<string> GetModelInfo(
        [Description("Model asset URL.")] string modelUrl,
        CancellationToken cancellationToken = default) =>
        SendAsync("get_model_info", new { modelUrl }, cancellationToken);

    [McpServerTool, Description("Set authored morph target weights on an entity's ModelComponent. Game Studio asks for approval.")]
    public Task<string> SetMorphWeights(
        [Description("Exact entity name.")] string entityName,
        [Description("Object of morph target name to weight, such as {\"jawOpen\":0.5}.")] JsonElement weights,
        CancellationToken cancellationToken = default) =>
        SendAsync("set_morph_weights", new { entityName, weights }, cancellationToken);

    [McpServerTool, Description("Make an entity follow a bone of another entity's model, such as hair on a head. Game Studio asks for approval.")]
    public Task<string> AttachToBone(
        [Description("Entity to attach.")] string entityName,
        [Description("Entity with the skinned model.")] string targetEntity,
        [Description("Bone name from get_model_info.")] string boneName,
        CancellationToken cancellationToken = default) =>
        SendAsync("attach_to_bone", new { entityName, targetEntity, boneName }, cancellationToken);

    [McpServerTool, Description("Find entities in the open scene by name fragment and/or component type.")]
    public Task<string> FindEntities(
        [Description("Part of the entity name.")] string? nameContains = null,
        [Description("Component type name, such as ModelComponent.")] string? componentType = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("find_entities", new { nameContains, componentType }, cancellationToken);

    [McpServerTool, Description("Move or rename an asset. Game Studio asks for approval.")]
    public Task<string> MoveAsset(
        [Description("Asset URL as returned by list_assets.")] string url,
        [Description("Destination folder; omit to stay. Empty string means the root.")] string? folder = null,
        [Description("New name; omit to keep.")] string? newName = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("move_asset", new { url, folder, newName }, cancellationToken);

    [McpServerTool, Description("Copy an asset. Game Studio asks for approval.")]
    public Task<string> DuplicateAsset(
        [Description("Asset URL as returned by list_assets.")] string url,
        [Description("Name of the copy.")] string newName,
        [Description("Asset folder, such as Models/Props.")] string? folder = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("duplicate_asset", new { url, newName, folder }, cancellationToken);

    [McpServerTool, Description("Delete an unused asset. Refuses if other assets reference it. Game Studio asks for approval.")]
    public Task<string> DeleteAsset(
        [Description("Asset URL as returned by list_assets.")] string url,
        CancellationToken cancellationToken = default) =>
        SendAsync("delete_asset", new { url }, cancellationToken);

    [McpServerTool, Description("List what an asset references and what references it.")]
    public Task<string> GetAssetDependencies(
        [Description("Asset URL as returned by list_assets.")] string url,
        CancellationToken cancellationToken = default) =>
        SendAsync("get_asset_dependencies", new { url }, cancellationToken);

    [McpServerTool, Description("Create an empty scene asset. Game Studio asks for approval.")]
    public Task<string> CreateScene(
        [Description("Scene name.")] string name,
        [Description("Asset folder, such as Models/Props.")] string? folder = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("create_scene", new { name, folder }, cancellationToken);

    [McpServerTool, Description("Open a scene, prefab or other asset in its editor.")]
    public Task<string> OpenAsset(
        [Description("Asset URL as returned by list_assets.")] string url,
        CancellationToken cancellationToken = default) =>
        SendAsync("open_asset", new { url }, cancellationToken);

    [McpServerTool, Description("Move an entity, with its children, under another parent. Its local transform is kept, so it may move in world space. Game Studio asks for approval.")]
    public Task<string> SetEntityParent(
        [Description("Exact entity name.")] string entityName,
        [Description("Parent entity name; omit for the scene root.")] string? parentName = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("set_entity_parent", new { entityName, parentName }, cancellationToken);

    [McpServerTool, Description("Copy an entity and its children. Game Studio asks for approval.")]
    public Task<string> DuplicateEntity(
        [Description("Exact entity name.")] string entityName,
        [Description("Name of the copy.")] string newName,
        CancellationToken cancellationToken = default) =>
        SendAsync("duplicate_entity", new { entityName, newName }, cancellationToken);

    [McpServerTool, Description("Create a prefab asset from an entity and its children. Game Studio asks for approval.")]
    public Task<string> CreatePrefab(
        [Description("Exact entity name.")] string entityName,
        [Description("Prefab name.")] string name,
        [Description("Asset folder, such as Models/Props.")] string? folder = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("create_prefab", new { entityName, name, folder }, cancellationToken);

    [McpServerTool, Description("Place a prefab instance in the open scene. Game Studio asks for approval.")]
    public Task<string> InstantiatePrefab(
        [Description("Prefab asset URL.")] string prefabUrl,
        [Description("Parent entity name; omit for the scene root.")] string? parentName = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("instantiate_prefab", new { prefabUrl, parentName }, cancellationToken);

    [McpServerTool, Description("Undo the last editor action. Game Studio asks for approval.")]
    public Task<string> Undo(
        CancellationToken cancellationToken = default) =>
        SendAsync("undo", new { }, cancellationToken);

    [McpServerTool, Description("Redo the last undone editor action. Game Studio asks for approval.")]
    public Task<string> Redo(
        CancellationToken cancellationToken = default) =>
        SendAsync("redo", new { }, cancellationToken);

    [McpServerTool, Description("Read recent editor and running-game log messages.")]
    public Task<string> ReadLogs(
        [Description("Maximum entries.")] int limit = 100,
        [Description("Debug, Verbose, Info, Warning, Error or Fatal.")] string? minimumLevel = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("read_logs", new { limit, minimumLevel }, cancellationToken);

    [McpServerTool, Description("Start the last built game. Game Studio asks for approval.")]
    public Task<string> RunGame(
        [Description("Debug or Release.")] string configuration = "Debug",
        CancellationToken cancellationToken = default) =>
        SendAsync("run_game", new { configuration }, cancellationToken);

    [McpServerTool, Description("Stop the game started by run_game.")]
    public Task<string> StopGame(
        CancellationToken cancellationToken = default) =>
        SendAsync("stop_game", new { }, cancellationToken);

    [McpServerTool, Description("List concrete types creatable for a base type, such as ParticleSpawner, ParticleInitializer, ParticleUpdater, ShapeBuilder or ParticleMaterial, with their properties.")]
    public Task<string> ListTypes(
        [Description("Base type name.")] string baseType,
        CancellationToken cancellationToken = default) =>
        SendAsync("list_types", new { baseType }, cancellationToken);

    [McpServerTool, Description("Set a nested value on an asset or component, including list and dictionary items. Game Studio asks for approval.")]
    public Task<string> SetValue(
        [Description("Member path, such as ParticleSystem.Emitters[0].Spawners or Animations.")] string path,
        [Description("New value. Reference assets with {\"asset\":\"url\"}.")] JsonElement value,
        [Description("Target asset URL. Omit when targeting an entity component.")] string? assetUrl = null,
        [Description("Target entity, with componentType.")] string? entityName = null,
        [Description("Component type on that entity.")] string? componentType = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("set_value", new { path, value, assetUrl, entityName, componentType }, cancellationToken);

    [McpServerTool, Description("Add to a list or dictionary: particle emitters, spawners, initializers, updaters, entity animations and so on. Game Studio asks for approval.")]
    public Task<string> AddItem(
        [Description("Member path, such as ParticleSystem.Emitters[0].Spawners or Animations.")] string path,
        [Description("Type to create, from list_types.")] string? typeName = null,
        [Description("Dictionary key, such as an animation name.")] string? key = null,
        [Description("Existing value, such as {\"asset\":\"url\"}, instead of a new object.")] JsonElement? value = null,
        [Description("Object of initial member values for the new item.")] JsonElement? properties = null,
        [Description("Target asset URL. Omit when targeting an entity component.")] string? assetUrl = null,
        [Description("Target entity, with componentType.")] string? entityName = null,
        [Description("Component type on that entity.")] string? componentType = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("add_item", new { path, typeName, key, value, properties, assetUrl, entityName, componentType }, cancellationToken);

    [McpServerTool, Description("Remove a list index or dictionary key. Game Studio asks for approval.")]
    public Task<string> RemoveItem(
        [Description("Member path, such as ParticleSystem.Emitters[0].Spawners or Animations.")] string path,
        [Description("List index or dictionary key.")] string key,
        [Description("Target asset URL. Omit when targeting an entity component.")] string? assetUrl = null,
        [Description("Target entity, with componentType.")] string? entityName = null,
        [Description("Component type on that entity.")] string? componentType = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("remove_item", new { path, key, assetUrl, entityName, componentType }, cancellationToken);

    [McpServerTool, Description("Create a primitive model asset. Game Studio asks for approval.")]
    public Task<string> CreateProceduralModel(
        [Description("Cube, Sphere, GeoSphere, Plane, Cylinder, Cone, Capsule, Torus or Teapot.")] string shape,
        [Description("Asset name.")] string name,
        [Description("Asset folder.")] string? folder = null,
        [Description("Material asset URL.")] string? materialUrl = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("create_procedural_model", new { shape, name, folder, materialUrl }, cancellationToken);

    [McpServerTool, Description("Place many prefab instances at seeded random positions, turns and scales inside a flat area. Game Studio asks for approval.")]
    public Task<string> ScatterPrefab(
        [Description("Prefab asset URL.")] string prefabUrl,
        [Description("1 to 1000.")] int count = 10,
        [Description("Area width.")] float sizeX = 10,
        [Description("Area depth.")] float sizeZ = 10,
        [Description("Centre X.")] float centerX = 0,
        [Description("Height.")] float centerY = 0,
        [Description("Centre Z.")] float centerZ = 0,
        [Description("Random seed.")] int seed = 1,
        [Description("Smallest scale.")] float minScale = 1,
        [Description("Largest scale.")] float maxScale = 1,
        [Description("Parent entity.")] string? parentName = null,
        CancellationToken cancellationToken = default) =>
        SendAsync("scatter_prefab", new { prefabUrl, count, sizeX, sizeZ, centerX, centerY, centerZ, seed, minScale, maxScale, parentName }, cancellationToken);

    [McpServerTool, Description("Write a runtime script into the game project: McpAnimationPlayer (play, cross-fade and layer animation clips) or McpTwoBoneIk (arm or leg inverse kinematics). Build the game afterwards, then add it as a component. Game Studio asks for approval.")]
    public Task<string> AddGameScript(
        [Description("McpAnimationPlayer, McpTwoBoneIk, McpChainIk, McpLookAt, McpKeyframeAnimator, McpBoneCollider, McpRagdoll, McpSequencer, McpNavAgent, McpStateMachine, McpBehaviorTree, McpDialogue, McpAttributes or McpDataTable.")] string script,
        CancellationToken cancellationToken = default) =>
        SendAsync("add_game_script", new { script }, cancellationToken);

    [McpServerTool, Description("Capture the Game Studio window, including the scene view. Game Studio must be visible on screen. Game Studio asks for approval.")]
    public async Task<ContentBlock> CaptureScreenshot(CancellationToken cancellationToken = default)
    {
        JsonElement result = await bridge.SendAsync("capture_screenshot", new { }, cancellationToken);
        return ImageContentBlock.FromBytes(Convert.FromBase64String(result.GetProperty("png").GetString()!), "image/png");
    }

    private async Task<string> SendAsync(string operation, object arguments, CancellationToken cancellationToken) =>
        JsonSerializer.Serialize(await bridge.SendAsync(operation, arguments, cancellationToken));
}
