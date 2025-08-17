using System.Text.RegularExpressions;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Extensions;
using Microsoft.OpenApi.Models;
using Microsoft.OpenApi.Readers;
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
        string text;
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            var http = _httpClientFactory.CreateClient();
            using var resp = await http.GetAsync(uri, ct);
            var contentType = resp.Content.Headers.ContentType?.ToString() ?? "(unknown)";
            var status = (int)resp.StatusCode;
            text = await resp.Content.ReadAsStringAsync(ct);

            Console.Error.WriteLine($"[OpenAPI] HTTP {status}, Content-Type: {contentType}, Len: {text.Length}");
            Console.Error.WriteLine($"[OpenAPI] Preview: {text.Trim().Replace("\n", " ").Replace("\r", " ")}".Substring(0, Math.Min(300, text.Length)));
        }
        else
        {
            text = await File.ReadAllTextAsync(source, ct);
            Console.Error.WriteLine($"[OpenAPI] File len: {text.Length}");
            Console.Error.WriteLine($"[OpenAPI] Preview: {text.Trim().Replace("\n", " ").Replace("\r", " ")}".Substring(0, Math.Min(300, text.Length)));
        }

        // Yaygın HTML/boş içerik kontrolleri
        var trimmed = text.TrimStart();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new InvalidOperationException("OpenAPI source returned empty content.");
        if (trimmed.StartsWith("<"))
            throw new InvalidOperationException("Got HTML instead of OpenAPI JSON/YAML. Are you hitting the UI or a 401/404 page? Use .../swagger/v1/swagger.json");

        var reader = new OpenApiStringReader(new OpenApiReaderSettings
        {
            ReferenceResolution = ReferenceResolutionSetting.DoNotResolveReferences,
        });

        OpenApiDiagnostic diag;
        OpenApiDocument? doc;
        try
        {
            doc = reader.Read(text, out diag);
        }
        catch (Exception ex)
        {
            // Hata nedenini daha görünür yap
            throw new InvalidOperationException($"OpenAPI parse failed: {ex.Message}. Hint: Check that the URL returns raw JSON/YAML, not HTML.", ex);
        }

        if (diag?.Errors?.Count > 0)
        {
            Console.Error.WriteLine($"[OpenAPI] Diagnostics: {string.Join("; ", diag.Errors.Select(e => e.Message))}");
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

    public string GetComponentSchemaJson(string name)
    {
        if (Document?.Components?.Schemas is null || !Document.Components.Schemas.TryGetValue(name, out var schema))
            throw new KeyNotFoundException($"Schema '{name}' not found in components.");
        // Serialize OpenApiSchema to JSON (OpenAPI v3)
        return schema.SerializeAsJson(OpenApiSpecVersion.OpenApi3_0);
    }

    public OperationDetails GetOperationDetails(string? operationId, string? method, string? path)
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
        var parameters = (op.Parameters ?? new List<OpenApiParameter>())
            .Select(param => new ParameterInfo
            {
                Name = param.Name,
                In = param.In?.ToString() ?? string.Empty,
                Required = param.Required,
                SchemaJson = param.Schema?.SerializeAsJson(OpenApiSpecVersion.OpenApi3_0)
            })
            .ToList();

        // Request body
        var reqBodies = new List<BodyPart>();
        if (op.RequestBody is OpenApiRequestBody rb && rb.Content is not null)
        {
            foreach (var (mediaType, content) in rb.Content)
            {
                var schemaJson = content.Schema?.SerializeAsJson(OpenApiSpecVersion.OpenApi3_0);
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
                    SchemaJson = content.Schema?.SerializeAsJson(OpenApiSpecVersion.OpenApi3_0)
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
