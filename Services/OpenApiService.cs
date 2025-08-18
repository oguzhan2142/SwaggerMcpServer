
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Extensions;
using Microsoft.OpenApi.Models;
using SwaggerMcpServer.Models;

namespace SwaggerMcpServer;

/// <summary>
/// Reads and indexes an OpenAPI (Swagger) document and exposes query helpers.
/// </summary>
public sealed class OpenApiService
{
    private readonly IHttpClientFactory _httpClientFactory;

    public OpenApiService(IHttpClientFactory httpClientFactory)
        => _httpClientFactory = httpClientFactory;

    public OpenApiDocument? Document { get; private set; }
    public DateTimeOffset? LoadedAt { get; private set; }

    // operationId -> (path, method, operation)
    private readonly Dictionary<string, (string Path, string Method, OpenApiOperation Op)> _byId
        = new(StringComparer.OrdinalIgnoreCase);

    public bool IsLoaded => Document is not null;

    public async Task LoadAsync(string source, CancellationToken ct = default)
    {


        OpenApiDocument? doc;
        try
        {

            var d = await OpenApiDocument.LoadAsync(source, new Microsoft.OpenApi.Reader.OpenApiReaderSettings
            {

            });

            doc = d?.Document;

        }
        catch (Exception ex)
        {
            // Hata nedenini daha görünür yap
            throw new InvalidOperationException($"OpenAPI parse failed: {ex.Message}. Hint: Check that the URL returns raw JSON/YAML, not HTML.", ex);
        }


        Document = doc ?? throw new InvalidOperationException("Failed to read OpenAPI document (null).");
        LoadedAt = DateTimeOffset.UtcNow;
        BuildIndexes();
    }

    private void BuildIndexes()
    {
        _byId.Clear();
        if (Document?.Paths is null) return;

        foreach (var (path, pathItem) in Document.Paths)
        {
            foreach (var kv in pathItem.Operations)
            {
                var method = kv.Key.ToString().ToUpperInvariant();
                var op = kv.Value;
                var opId = string.IsNullOrWhiteSpace(op.OperationId)
                    ? MakeSyntheticOperationId(method, path)
                    : op.OperationId!;
                _byId[opId] = (path, method, op);
            }
        }
    }

    private static string MakeSyntheticOperationId(string method, string path)
    {
        // e.g. GET_/users/{id} -> GET_users_id
        var id = method + "_" + path.Trim();
        id = id.Replace("/", "_");
        id = Regex.Replace(id, "[^A-Za-z0-9_]+", "");
        return id;
    }

    public IReadOnlyList<OperationInfo> ListOperations(string? tag = null, string? search = null)
    {
        if (Document?.Paths is null) return [];
        var items = new List<OperationInfo>();
        foreach (var (path, pathItem) in Document.Paths)
        {
            foreach (var kv in pathItem.Operations)
            {
                var method = kv.Key.ToString().ToUpperInvariant();
                var op = kv.Value;
                var opId = string.IsNullOrWhiteSpace(op.OperationId) ? MakeSyntheticOperationId(method, path) : op.OperationId!;
                var tags = op.Tags?.Select(t => t.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToList() ?? new();
                if (!string.IsNullOrWhiteSpace(tag) && !tags.Contains(tag))
                    continue;
                if (!string.IsNullOrWhiteSpace(search))
                {
                    var hay = $"{opId} {method} {path} {op.Summary} {op.Description}".ToLowerInvariant();
                    if (!hay.Contains(search!.ToLowerInvariant()))
                        continue;
                }

                items.Add(new OperationInfo
                {
                    Id = opId,
                    Method = method,
                    Path = path,
                    Summary = op.Summary ?? op.Description,
                    Tags = tags
                });
            }
        }
        return items;
    }

    public IReadOnlyList<string> ListComponentSchemas()
        => Document?.Components?.Schemas?.Keys?.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList() ?? [];

    public async Task<string> GetComponentSchemaJson(string name)
    {

        if (Document?.Components?.Schemas is null || !Document.Components.Schemas.TryGetValue(name, out var schema))
            throw new KeyNotFoundException($"Schema '{name}' not found in components.");
        // Serialize OpenApiSchema to JSON (OpenAPI v3)

        var str = await schema.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0);
        return str;
    }

    public async Task<OperationDetails> GetOperationDetails(string? operationId, string? method, string? path)
    {
        (string Path, string Method, OpenApiOperation Op) tuple;

        if (!string.IsNullOrWhiteSpace(operationId))
        {
            if (!_byId.TryGetValue(operationId!, out tuple))
                throw new KeyNotFoundException($"OperationId '{operationId}' not found.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(method))
                throw new ArgumentException("Provide either operationId, or both method and path.");
            method = method!.ToUpperInvariant();
            var synthetic = MakeSyntheticOperationId(method, path!);
            if (!_byId.TryGetValue(synthetic, out tuple))
                throw new KeyNotFoundException($"Operation (method={method}, path={path}) not found.");
        }

        var (p, m, op) = tuple;

        // Parameters
        var parametersTask = op.Parameters?.Select(async param => new ParameterInfo
        {
            Name = param.Name,
            In = param.In?.ToString() ?? string.Empty,
            Required = param.Required,
            SchemaJson = await param.Schema.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0)
        }).ToList();

        var parame = await Task.WhenAll(parametersTask);
        var parameters = parame.ToList();
        // Request body
        var reqBodies = new List<BodyPart>();
        if (op.RequestBody is OpenApiRequestBody rb && rb.Content is not null)
        {
            foreach (var (mediaType, content) in rb.Content)
            {
                var schemaJson = await content.Schema?.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0);
                reqBodies.Add(new BodyPart
                {
                    MediaType = mediaType,
                    SchemaJson = schemaJson
                });
            }
        }

        // Responses
        var responses = new List<ResponsePart>();
        foreach (var (statusCode, resp) in op.Responses)
        {
            if (resp.Content is null || resp.Content.Count == 0)
            {
                responses.Add(new ResponsePart
                {
                    StatusCode = statusCode,
                    MediaType = null,
                    SchemaJson = null
                });
                continue;
            }

            foreach (var (mediaType, content) in resp.Content)
            {
                responses.Add(new ResponsePart
                {
                    StatusCode = statusCode,
                    MediaType = mediaType,
                    SchemaJson = await content.Schema?.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0)
                });
            }
        }

        return new OperationDetails
        {
            OperationId = op.OperationId ?? MakeSyntheticOperationId(m, p),
            Method = m,
            Path = p,
            Summary = op.Summary ?? op.Description,
            Tags = op.Tags?.Select(t => t.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToList() ?? new(),
            Parameters = parameters,
            RequestBody = reqBodies,
            Responses = responses
        };
    }

}
