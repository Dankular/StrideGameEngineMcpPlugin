#nullable enable

using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Stride.Core;
using Stride.Core.Assets.Editor.Services;
using Stride.Core.Assets.Editor.ViewModels;
using Stride.Core.Assets.Presentation.ViewModels;
using Stride.Core.Diagnostics;
using Stride.Core.Reflection;

namespace StrideMcpPlugin.Editor;

public sealed class McpEditorPlugin : AssetsPlugin
{
    private const int Port = 9877;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private TcpListener? _listener;
    private CancellationTokenSource? _shutdown;
    private Task? _listenerTask;
    private SessionViewModel? _session;
    private ILogger? _logger;

    public override void Initialize(IEditorPluginContext context)
    {
        base.Initialize(context);
        _logger = context.Logger;
        Log("Initialize called.");
    }

    public override void InitializeSession(ISessionPluginContext context)
    {
        var session = (SessionViewModel)context.Session;
        context.OnClose(Close);
        _session = session;
        StrideEditorFeedback.StartCapture();
        _shutdown = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Loopback, Port);
        try
        {
            _listener.Start();
        }
        catch (Exception exception)
        {
            Log($"listener.Start() failed: {exception}");
            throw;
        }
        _listenerTask = ListenAsync(_listener, _shutdown.Token);
        Log("InitializeSession called; TCP listener started.");
    }

    private async Task ListenAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(cancellationToken);
                try
                {
                    await HandleClientAsync(client, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _logger?.Error("A Stride MCP bridge client disconnected unexpectedly.", exception);
                    Log($"client handler error: {exception}");
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (SocketException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger?.Error("The Stride MCP bridge stopped unexpectedly.", exception);
            Log($"listener loop died: {exception}");
        }
        finally
        {
            listener.Stop();
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        using var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\n" };

        string? line = await reader.ReadLineAsync(cancellationToken);
        if (line is null)
            return;

        Log($"bridge request received: {line}");

        BridgeRequest? request = null;
        BridgeResponse response;
        try
        {
            request = JsonSerializer.Deserialize<BridgeRequest>(line, JsonOptions);
            if (request is null ||
                string.IsNullOrWhiteSpace(request.RequestId) ||
                string.IsNullOrWhiteSpace(request.Operation) ||
                request.Arguments.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("The bridge request is missing required fields.");
            }

            SessionViewModel session = _session
                ?? throw new InvalidOperationException("The Stride editor session is not available.");
            object data;
            if (request.Operation == "execute_script")
            {
                string script = GetRequiredString(request.Arguments, "script");
                bool approved = await session.Dispatcher.InvokeAsync(
                    () => StrideScriptRunner.ConfirmExecution(script),
                    cancellationToken);
                if (!approved)
                    throw new InvalidOperationException("Script execution was declined in Game Studio.");

                data = await StrideScriptRunner.ExecuteAsync(session, script, cancellationToken);
            }
            else if (request.Operation == "build_game")
            {
                string configuration = GetOptionalString(request.Arguments, "configuration") ?? "Debug";
                StrideBuildTarget target = await session.Dispatcher.InvokeAsync(
                    () => StrideBuildRunner.GetTarget(session, configuration),
                    cancellationToken);
                bool approved = await session.Dispatcher.InvokeAsync(
                    () => StrideScriptRunner.ConfirmOperation(
                        "Confirm Stride game build",
                        "Game Studio is requesting a .NET build. Review the project and configuration before approving.",
                        $"{target.Configuration}: {target.ProjectFile}"),
                    cancellationToken);
                if (!approved)
                    throw new InvalidOperationException("The game build was declined in Game Studio.");

                data = await StrideBuildRunner.BuildAsync(target, cancellationToken);
            }
            else if (request.Operation is "delete_asset" or "open_asset")
            {
                string url = GetRequiredString(request.Arguments, "url");
                if (request.Operation == "delete_asset")
                    await ApproveAsync(session, "Confirm Stride asset deletion", DescribeSceneChange(request), cancellationToken);
                Task<object> task = await session.Dispatcher.InvokeAsync(
                    () => request.Operation == "delete_asset"
                        ? StrideAssetOperations.DeleteAssetAsync(session, url)
                        : StrideAssetOperations.OpenAssetAsync(session, url),
                    cancellationToken);
                data = await task;
            }
            else if (request.Operation == "capture_screenshot")
            {
                await ApproveAsync(session, "Confirm screenshot",
                    "The area of the screen covered by the Game Studio window will be sent to the assistant.", cancellationToken);
                // Let the dialog disappear from the screen before copying it.
                await Task.Delay(400, cancellationToken);
                data = await session.Dispatcher.InvokeAsync(StrideEditorFeedback.CaptureScreenshot, cancellationToken);
            }
            else if (request.Operation == "run_game")
            {
                string configuration = GetOptionalString(request.Arguments, "configuration") ?? "Debug";
                string executable = await session.Dispatcher.InvokeAsync(
                    () => StrideBuildRunner.FindExecutable(StrideBuildRunner.GetTarget(session, configuration)),
                    cancellationToken);
                await ApproveAsync(session, "Confirm running the game", executable, cancellationToken);
                data = StrideEditorFeedback.RunGame(executable);
            }
            else if (request.Operation == "add_game_script")
            {
                string script = GetRequiredString(request.Arguments, "script");
                StrideBuildTarget target = await session.Dispatcher.InvokeAsync(
                    () => StrideBuildRunner.GetTarget(session, "Debug"),
                    cancellationToken);
                await ApproveAsync(session, "Confirm adding a game script",
                    $"{script} into {Path.GetDirectoryName(target.ProjectFile)}", cancellationToken);
                data = StrideGameScripts.Install(target.ProjectFile, script);
            }
            else if (request.Operation == "save_scene")
            {
                bool approved = await session.Dispatcher.InvokeAsync(
                    () => StrideScriptRunner.ConfirmOperation(
                        "Confirm Stride save",
                        "This saves every unsaved change in the Game Studio session, not only the open scene.",
                        "save_scene"),
                    cancellationToken);
                if (!approved)
                    throw new InvalidOperationException("The save was declined in Game Studio.");

                Task<object> save = await session.Dispatcher.InvokeAsync(
                    () => StrideAssetOperations.SaveSessionAsync(session),
                    cancellationToken);
                data = await save;
            }
            else if (RequiresSceneChangeApproval(request.Operation))
            {
                bool approved = await session.Dispatcher.InvokeAsync(
                    () => StrideScriptRunner.ConfirmOperation(
                        "Confirm Stride scene change",
                        "Review the requested scene edit. Game Studio will record the change in its undo/redo history where supported.",
                        DescribeSceneChange(request)),
                    cancellationToken);
                if (!approved)
                    throw new InvalidOperationException("The scene change was declined in Game Studio.");

                data = await session.Dispatcher.InvokeAsync(
                    () => ExecuteOperation(session, request),
                    cancellationToken);
            }
            else
            {
                data = await session.Dispatcher.InvokeAsync(
                    () => ExecuteOperation(session, request),
                    cancellationToken);
            }

            response = new BridgeResponse(request.RequestId, true, data, null);
        }
        catch (Exception exception)
        {
            _logger?.Error("A Stride MCP bridge request failed.", exception);
            Log($"bridge request failed: {exception}");
            response = new BridgeResponse(request?.RequestId ?? string.Empty, false, null, exception.Message);
        }

        await writer.WriteLineAsync(JsonSerializer.Serialize(response, JsonOptions));
    }

    private static async Task ApproveAsync(
        SessionViewModel session, string title, string details, CancellationToken cancellationToken)
    {
        bool approved = await session.Dispatcher.InvokeAsync(
            () => StrideScriptRunner.ConfirmOperation(title, "Review the request before approving.", details),
            cancellationToken);
        if (!approved)
            throw new InvalidOperationException("The request was declined in Game Studio.");
    }

    private static object ExecuteOperation(SessionViewModel session, BridgeRequest request)
    {
        switch (request.Operation)
        {
            case "get_project_info":
            {
                var project = session.CurrentProject;
                var assets = session.AllAssets.ToArray();
                return new
                {
                    projectOpen = project is not null,
                    projectName = project?.Name,
                    projectPath = project?.ProjectPath.ToString(),
                    solutionPath = session.SolutionPath.ToString(),
                    assetCount = assets.Length
                };
            }
            case "list_assets":
            {
                int limit = request.Arguments.TryGetProperty("limit", out var limitValue) &&
                            limitValue.TryGetInt32(out var requestedLimit)
                    ? Math.Clamp(requestedLimit, 1, 500)
                    : 100;
                string search = request.Arguments.TryGetProperty("search", out var searchValue)
                    ? searchValue.GetString() ?? string.Empty
                    : string.Empty;

                var assets = session.AllAssets
                    .Where(asset => string.IsNullOrWhiteSpace(search) ||
                                    asset.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                                    asset.Url.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                                    asset.AssetType.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                    .Take(limit)
                    .Select(asset => new
                    {
                        asset.Name,
                        asset.Url,
                        assetType = asset.AssetType.FullName,
                        id = asset.Id.ToString()
                    })
                    .ToArray();

                return new { count = assets.Length, assets };
            }
            case "list_scene_entities":
                return StrideSceneOperations.ListEntities();
            case "list_entity_components":
                return StrideSceneOperations.ListComponents(
                    GetRequiredString(request.Arguments, "entityName"));
            case "create_entity":
                return StrideSceneOperations.CreateEntity(
                    GetRequiredString(request.Arguments, "name"),
                    GetOptionalString(request.Arguments, "parentName"));
            case "rename_entity":
                return StrideSceneOperations.RenameEntity(
                    GetRequiredString(request.Arguments, "entityName"),
                    GetRequiredString(request.Arguments, "newName"));
            case "set_entity_transform":
                return StrideSceneOperations.SetTransform(
                    GetRequiredString(request.Arguments, "entityName"),
                    GetOptionalFloat(request.Arguments, "positionX"),
                    GetOptionalFloat(request.Arguments, "positionY"),
                    GetOptionalFloat(request.Arguments, "positionZ"),
                    GetOptionalFloat(request.Arguments, "rotationX"),
                    GetOptionalFloat(request.Arguments, "rotationY"),
                    GetOptionalFloat(request.Arguments, "rotationZ"),
                    GetOptionalFloat(request.Arguments, "scaleX"),
                    GetOptionalFloat(request.Arguments, "scaleY"),
                    GetOptionalFloat(request.Arguments, "scaleZ"));
            case "add_component":
                return StrideSceneOperations.AddComponent(
                    GetRequiredString(request.Arguments, "entityName"),
                    GetRequiredString(request.Arguments, "componentType"));
            case "set_component_property":
                return StrideSceneOperations.SetComponentProperty(
                    GetRequiredString(request.Arguments, "entityName"),
                    GetRequiredString(request.Arguments, "componentType"),
                    GetRequiredString(request.Arguments, "propertyName"),
                    GetRequiredValue(request.Arguments, "value"));
            case "remove_component":
                return StrideSceneOperations.RemoveComponent(
                    GetRequiredString(request.Arguments, "entityName"),
                    GetRequiredString(request.Arguments, "componentType"));
            case "delete_entity":
                return StrideSceneOperations.DeleteEntity(
                    GetRequiredString(request.Arguments, "entityName"));
            case "create_material":
                return StrideAssetOperations.CreateMaterial(
                    session,
                    GetRequiredString(request.Arguments, "name"),
                    GetOptionalString(request.Arguments, "folder"),
                    GetOptionalString(request.Arguments, "diffuseTexture"));
            case "assign_texture":
                return StrideAssetOperations.AssignTexture(
                    session,
                    GetRequiredString(request.Arguments, "materialUrl"),
                    GetRequiredString(request.Arguments, "textureUrl"),
                    GetRequiredString(request.Arguments, "slot"));
            case "import_asset":
                return StrideAssetOperations.ImportAsset(session, GetRequiredString(request.Arguments, "filePath"), GetOptionalString(request.Arguments, "folder"));
            case "get_asset_properties":
                return StrideAssetOperations.GetAssetProperties(session, GetRequiredString(request.Arguments, "url"));
            case "set_asset_property":
                return StrideAssetOperations.SetAssetProperty(session, GetRequiredString(request.Arguments, "url"), GetRequiredString(request.Arguments, "propertyPath"), GetRequiredValue(request.Arguments, "value"));
            case "set_model_material":
                return StrideAssetOperations.SetModelMaterial(session, GetRequiredString(request.Arguments, "modelUrl"), GetRequiredString(request.Arguments, "slot"), GetRequiredString(request.Arguments, "materialUrl"));
            case "move_asset":
                return StrideAssetOperations.MoveAsset(session, GetRequiredString(request.Arguments, "url"), GetOptionalString(request.Arguments, "folder"), GetOptionalString(request.Arguments, "newName"));
            case "duplicate_asset":
                return StrideAssetOperations.DuplicateAsset(session, GetRequiredString(request.Arguments, "url"), GetRequiredString(request.Arguments, "newName"), GetOptionalString(request.Arguments, "folder"));
            case "get_asset_dependencies":
                return StrideAssetOperations.GetAssetDependencies(session, GetRequiredString(request.Arguments, "url"));
            case "create_scene":
                return StrideAssetOperations.CreateScene(session, GetRequiredString(request.Arguments, "name"), GetOptionalString(request.Arguments, "folder"));
            case "undo":
                return StrideAssetOperations.Undo(session, redo: false);
            case "redo":
                return StrideAssetOperations.Undo(session, redo: true);
            case "get_component_properties":
                return StrideSceneOperations.GetComponentProperties(GetRequiredString(request.Arguments, "entityName"), GetRequiredString(request.Arguments, "componentType"));
            case "create_ui_page":
                return StrideUiOperations.CreatePage(session, GetRequiredString(request.Arguments, "name"), GetOptionalString(request.Arguments, "folder"), GetElement(request.Arguments, "root"));
            case "list_ui_elements":
                return StrideUiOperations.ListElements(session, GetRequiredString(request.Arguments, "pageUrl"));
            case "add_ui_element":
                return StrideUiOperations.AddElement(session, GetRequiredString(request.Arguments, "pageUrl"), GetRequiredString(request.Arguments, "parentName"), GetElement(request.Arguments, "element"));
            case "remove_ui_element":
                return StrideUiOperations.RemoveElement(session, GetRequiredString(request.Arguments, "pageUrl"), GetRequiredString(request.Arguments, "elementName"));
            case "set_ui_element":
                return StrideUiOperations.SetProperties(session, GetRequiredString(request.Arguments, "pageUrl"), GetRequiredString(request.Arguments, "elementName"), GetElement(request.Arguments, "properties"));
            case "add_collider":
                return StrideSceneOperations.AddCollider(GetRequiredString(request.Arguments, "entityName"), GetRequiredString(request.Arguments, "shape"),
                    new Stride.Core.Mathematics.Vector3(GetOptionalFloat(request.Arguments, "x") ?? 1f, GetOptionalFloat(request.Arguments, "y") ?? 1f, GetOptionalFloat(request.Arguments, "z") ?? 1f),
                    GetOptionalString(request.Arguments, "body") ?? "static");
            case "add_bone_collider":
                return StrideSceneOperations.AddBoneCollider(session, GetRequiredString(request.Arguments, "targetEntity"), GetRequiredString(request.Arguments, "boneName"), GetRequiredString(request.Arguments, "shape"),
                    new Stride.Core.Mathematics.Vector3(GetOptionalFloat(request.Arguments, "x") ?? 0.1f, GetOptionalFloat(request.Arguments, "y") ?? 0.1f, GetOptionalFloat(request.Arguments, "z") ?? 0.1f),
                    new Stride.Core.Mathematics.Vector3(GetOptionalFloat(request.Arguments, "offsetX") ?? 0f, GetOptionalFloat(request.Arguments, "offsetY") ?? 0f, GetOptionalFloat(request.Arguments, "offsetZ") ?? 0f));
            case "get_model_info":
                return StrideSceneOperations.GetModelInfo(session, GetRequiredString(request.Arguments, "modelUrl"));
            case "set_morph_weights":
                return StrideSceneOperations.SetMorphWeights(session, GetRequiredString(request.Arguments, "entityName"),
                    request.Arguments.TryGetProperty("weights", out var weightsValue) ? weightsValue : default);
            case "attach_to_bone":
                return StrideSceneOperations.AttachToBone(session, GetRequiredString(request.Arguments, "entityName"), GetRequiredString(request.Arguments, "targetEntity"), GetRequiredString(request.Arguments, "boneName"));
            case "find_entities":
                return StrideSceneOperations.FindEntities(GetOptionalString(request.Arguments, "nameContains"), GetOptionalString(request.Arguments, "componentType"));
            case "set_entity_material":
                return StrideSceneOperations.SetEntityMaterial(session, GetRequiredString(request.Arguments, "entityName"), (int)(GetOptionalFloat(request.Arguments, "index") ?? 0), GetOptionalString(request.Arguments, "materialUrl"));
            case "set_entity_parent":
                return StrideSceneOperations.SetParent(GetRequiredString(request.Arguments, "entityName"), GetOptionalString(request.Arguments, "parentName"));
            case "duplicate_entity":
                return StrideSceneOperations.DuplicateEntity(session, GetRequiredString(request.Arguments, "entityName"), GetRequiredString(request.Arguments, "newName"));
            case "create_prefab":
                return StrideSceneOperations.CreatePrefab(session, GetRequiredString(request.Arguments, "entityName"), GetRequiredString(request.Arguments, "name"), GetOptionalString(request.Arguments, "folder"));
            case "instantiate_prefab":
                return StrideSceneOperations.InstantiatePrefab(session, GetRequiredString(request.Arguments, "prefabUrl"), GetOptionalString(request.Arguments, "parentName"));
            case "read_logs":
                return StrideEditorFeedback.ReadLogs((int)(GetOptionalFloat(request.Arguments, "limit") ?? 100), GetOptionalString(request.Arguments, "minimumLevel"));
            case "capture_screenshot":
                return StrideEditorFeedback.CaptureScreenshot();
            case "stop_game":
                return StrideEditorFeedback.StopGame();
            case "list_types":
                return StrideStructureOperations.ListTypes(GetRequiredString(request.Arguments, "baseType"));
            case "set_value":
                return StrideStructureOperations.SetValue(session, request.Arguments, GetRequiredString(request.Arguments, "path"), GetRequiredValue(request.Arguments, "value"));
            case "add_item":
                return StrideStructureOperations.AddItem(session, request.Arguments, GetRequiredString(request.Arguments, "path"), GetOptionalString(request.Arguments, "typeName"), GetOptionalString(request.Arguments, "key"),
                    request.Arguments.TryGetProperty("value", out var valueValue) && valueValue.ValueKind != JsonValueKind.Null ? valueValue : null,
                    request.Arguments.TryGetProperty("properties", out var propertiesValue) && propertiesValue.ValueKind != JsonValueKind.Null ? propertiesValue : null);
            case "remove_item":
                return StrideStructureOperations.RemoveItem(session, request.Arguments, GetRequiredString(request.Arguments, "path"), GetRequiredString(request.Arguments, "key"));
            case "create_procedural_model":
                return StrideStructureOperations.CreateProceduralModel(session, GetRequiredString(request.Arguments, "shape"), GetRequiredString(request.Arguments, "name"), GetOptionalString(request.Arguments, "folder"), GetOptionalString(request.Arguments, "materialUrl"));
            case "scatter_prefab":
                return StrideSceneOperations.ScatterPrefab(session, GetRequiredString(request.Arguments, "prefabUrl"), (int)(GetOptionalFloat(request.Arguments, "count") ?? 10), GetOptionalFloat(request.Arguments, "sizeX") ?? 10f, GetOptionalFloat(request.Arguments, "sizeZ") ?? 10f,
                    GetOptionalFloat(request.Arguments, "centerX") ?? 0f, GetOptionalFloat(request.Arguments, "centerY") ?? 0f, GetOptionalFloat(request.Arguments, "centerZ") ?? 0f, (int)(GetOptionalFloat(request.Arguments, "seed") ?? 1),
                    GetOptionalFloat(request.Arguments, "minScale") ?? 1f, GetOptionalFloat(request.Arguments, "maxScale") ?? 1f, GetOptionalString(request.Arguments, "parentName"));
            default:
                throw new InvalidOperationException($"Unsupported bridge operation '{request.Operation}'.");
        }
    }

    private static bool RequiresSceneChangeApproval(string operation) =>
        operation is "create_entity" or "rename_entity" or "set_entity_transform" or
            "add_component" or "set_component_property" or "remove_component" or
            "set_value" or "add_item" or "remove_item" or "create_procedural_model" or "scatter_prefab" or
            "delete_entity" or "create_material" or "assign_texture" or "set_morph_weights" or "attach_to_bone" or "create_ui_page" or "add_ui_element" or "remove_ui_element" or "set_ui_element" or "add_collider" or "add_bone_collider" or
            "import_asset" or "set_asset_property" or "set_model_material" or "move_asset" or "duplicate_asset" or "create_scene" or "undo" or "redo" or "set_entity_material" or "set_entity_parent" or "duplicate_entity" or "create_prefab" or "instantiate_prefab" or "capture_screenshot";

    private static JsonElement GetElement(JsonElement arguments, string name) =>
        arguments.TryGetProperty(name, out JsonElement element) ? element : default;

    private static string DescribeSceneChange(BridgeRequest request)
    {
        string[] properties = request.Arguments.EnumerateObject()
            .Where(property => property.Name is not "requestId")
            .Select(property => $"{property.Name}: {property.Value.GetRawText()}")
            .ToArray();
        return $"{request.Operation}{Environment.NewLine}{string.Join(Environment.NewLine, properties)}";
    }

    private static string GetRequiredString(JsonElement arguments, string propertyName)
    {
        if (!arguments.TryGetProperty(propertyName, out JsonElement value) ||
            value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new InvalidDataException($"The bridge request requires a non-empty '{propertyName}' string.");
        }

        return value.GetString()!;
    }

    private static string? GetOptionalString(JsonElement arguments, string propertyName)
    {
        if (!arguments.TryGetProperty(propertyName, out JsonElement value) ||
            value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"The bridge request property '{propertyName}' must be a string.");
        return value.GetString();
    }

    private static float? GetOptionalFloat(JsonElement arguments, string propertyName)
    {
        if (!arguments.TryGetProperty(propertyName, out JsonElement value) ||
            value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (value.ValueKind != JsonValueKind.Number ||
            !value.TryGetSingle(out float number) ||
            !float.IsFinite(number))
            throw new InvalidDataException($"The bridge request property '{propertyName}' must be a finite number.");
        return number;
    }

    private static JsonElement GetRequiredValue(JsonElement arguments, string propertyName)
    {
        if (!arguments.TryGetProperty(propertyName, out JsonElement value) ||
            value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            throw new InvalidDataException($"The bridge request requires a non-null '{propertyName}' value.");
        return value;
    }

    private void Close()
    {
        _session = null;
        StrideEditorFeedback.Shutdown();
        _shutdown?.Cancel();
        _listener?.Stop();
        _shutdown?.Dispose();
        _shutdown = null;
        _listener = null;
        _listenerTask = null;
    }

    private sealed record BridgeRequest(string RequestId, string Operation, JsonElement Arguments);

    private sealed record BridgeResponse(string RequestId, bool Success, object? Data, string? Error);

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "stride", "stridemcp-plugin.log");

    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch
        {
            // ignore logging failures
        }
    }
}

/// <summary>
/// Entry point invoked explicitly by the StrideMcpBootstrap startup hook.
/// Module initializers are not executed when an assembly is loaded without
/// touching any of its members, so the bootstrap must call this directly.
/// </summary>
public static class McpPluginEntry
{
    private static bool _initialized;

    public static void Initialize()
    {
        if (_initialized)
            return;
        _initialized = true;

        Log("Plugin entry point invoked by bootstrap.");
        var pluginTypesAssembly = typeof(McpEditorPlugin).Assembly;
        var assetsPluginType = typeof(AssetsPlugin);
        Log($"AssetsPlugin (sobrescrito por el plugin) esta en: {assetsPluginType.Assembly.Location} (contexto: {AssemblyLoadContext.GetLoadContext(assetsPluginType.Assembly)?.Name ?? "Default"})");
        Log($"El plugin assembly fue cargado en el contexto: {AssemblyLoadContext.GetLoadContext(pluginTypesAssembly)?.Name ?? "Default"}");
        Log($"AssetsPlugin.RegisteredPlugins count: {AssetsPlugin.RegisteredPlugins.Count}");
        AssemblyRegistry.Register(pluginTypesAssembly, AssemblyCommonCategories.Assets);
        // Registering the assembly can already have discovered the plugin; registering it twice throws.
        if (!AssetsPlugin.RegisteredPlugins.Any(plugin => plugin is McpEditorPlugin))
            AssetsPlugin.RegisterPlugin(typeof(McpEditorPlugin));
        Log($"Tras RegisterPlugin: RegisteredPlugins count = {AssetsPlugin.RegisteredPlugins.Count}, tipos: [{string.Join(", ", AssetsPlugin.RegisteredPlugins.Select(p => p.GetType().FullName))}]");
    }

    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "stride", "stridemcp-plugin.log"),
                $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch
        {
            // ignore logging failures
        }
    }
}
