namespace SwaggerMcpServer.Models;

public sealed class ResponsePart
{
    public string StatusCode { get; set; } = "200";
    public string? MediaType { get; set; }
    public string? SchemaJson { get; set; }
}
