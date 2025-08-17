namespace SwaggerMcpServer.Models;

public sealed class ParameterInfo
{
    public string Name { get; set; } = "";
    public string In { get; set; } = "";
    public bool Required { get; set; }
    public string? SchemaJson { get; set; }
}
