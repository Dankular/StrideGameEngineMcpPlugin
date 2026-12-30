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

    [McpServerTool, Description("Capture the Game Studio window, including the scene view. Game Studio must be visible on screen. Game Studio asks for approval.")]
    public async Task<ContentBlock> CaptureScreenshot(CancellationToken cancellationToken = default)
    {
        JsonElement result = await bridge.SendAsync("capture_screenshot", new { }, cancellationToken);
        return ImageContentBlock.FromBytes(Convert.FromBase64String(result.GetProperty("png").GetString()!), "image/png");
    }

    private async Task<string> SendAsync(string operation, object arguments, CancellationToken cancellationToken) =>
        JsonSerializer.Serialize(await bridge.SendAsync(operation, arguments, cancellationToken));
}
