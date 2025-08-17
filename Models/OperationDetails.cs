namespace SwaggerMcpServer.Models;

public sealed class OperationDetails
{
    public string OperationId { get; set; } = "";
    public string Method { get; set; } = "";
    public string Path { get; set; } = "";
    public string? Summary { get; set; }
    public List<string> Tags { get; set; } = new();
    public List<ParameterInfo> Parameters { get; set; } = new();
    public List<BodyPart> RequestBody { get; set; } = new();
    public List<ResponsePart> Responses { get; set; } = new();
}
