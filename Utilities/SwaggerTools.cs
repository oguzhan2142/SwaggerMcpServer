using System.ComponentModel;
using System.Text.Json;
using System.Threading.Tasks;
using ModelContextProtocol.Server;

namespace SwaggerMcpServer;

/// <summary>
/// MCP tools exposing OpenAPI operations & schemas.
/// </summary>
[McpServerToolType]
public static class SwaggerTools
{
    // DI parameters are supported by the MCP C# SDK
    // Return types: we return JSON strings to keep content explicit.
    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    [McpServerTool(Name = "reload_openapi"), Description("Reload the OpenAPI document from a URL or file path.")]
    public static async Task<string> ReloadOpenApi(OpenApiService svc, [Description("URL or file path to the OpenAPI document")] string source, CancellationToken ct)
    {
        await svc.LoadAsync(source, ct);
        return JsonSerializer.Serialize(new { ok = true, loadedAt = svc.LoadedAt, source }, _jsonOptions);
    }

    [McpServerTool(Name = "list_openapi_operations"), Description("List operations in the OpenAPI document, optionally filtered by tag and text search.")]
    public static string ListOperations(OpenApiService svc, [Description("Optional tag filter")] string? tag = null, [Description("Optional free-text search")] string? search = null)
    {
        EnsureLoaded(svc);
        var list = svc.ListOperations(tag, search);
        return JsonSerializer.Serialize(new { count = list.Count, operations = list }, _jsonOptions);
    }

    [McpServerTool(Name = "get_operation_details"), Description("Get method, path, parameters, request body and responses for an operation.")]
    public static string GetOperationDetails(OpenApiService svc,
        [Description("OperationId (preferred). If omitted, provide method and path.")] string? operationId = null,
        [Description("HTTP method, e.g., GET/POST/PUT...")] string? method = null,
        [Description("Path template, e.g., /users/{id}")] string? path = null)
    {
        EnsureLoaded(svc);
        var details = svc.GetOperationDetails(operationId, method, path);
        return JsonSerializer.Serialize(details, _jsonOptions);
    }

    [McpServerTool(Name = "list_component_schemas"), Description("List component schema names under components/schemas.")]
    public static string ListComponentSchemas(OpenApiService svc)
    {
        EnsureLoaded(svc);
        var names = svc.ListComponentSchemas();
        return JsonSerializer.Serialize(new { count = names.Count, names }, _jsonOptions);
    }

    [McpServerTool(Name = "get_component_schema"), Description("Return raw JSON (OpenAPI v3 shape) for a component schema by name.")]
    public static async Task<string> GetComponentSchema(OpenApiService svc, [Description("Schema name under components/schemas")] string name)
    {
        EnsureLoaded(svc);
        var json = await svc.GetComponentSchemaJson(name);
        // Wrap to keep MCP responses consistent
        return JsonSerializer.Serialize(new { name, schema = JsonDocument.Parse(json).RootElement }, _jsonOptions);
    }

    private static void EnsureLoaded(OpenApiService svc)
    {
        if (!svc.IsLoaded)
            throw new InvalidOperationException("OpenAPI document is not loaded. Call reload_openapi first or set OPENAPI_URL.");
    }
}
