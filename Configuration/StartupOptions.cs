namespace SwaggerMcpServer;
/// <summary>
/// Options to preload an OpenAPI document on server start.
/// </summary>
public sealed class StartupOptions
{
    public string OpenApiSource { get; init; } = "";
}
