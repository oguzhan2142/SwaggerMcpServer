namespace SwaggerMcpServer.Models;

public sealed class BodyPart
{
    public string MediaType { get; set; } = "application/json";
    public string? SchemaJson { get; set; }
}
