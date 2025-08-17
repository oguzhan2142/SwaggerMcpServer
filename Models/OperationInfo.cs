namespace SwaggerMcpServer.Models;

public sealed class OperationInfo
{
    public string Id { get; set; } = "";
    public string Method { get; set; } = "";
    public string Path { get; set; } = "";
    public string? Summary { get; set; }
    public List<string> Tags { get; set; } = new();
}
