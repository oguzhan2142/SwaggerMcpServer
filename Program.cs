using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SwaggerMcpServer;

var builder = Host.CreateApplicationBuilder(args);

// Log everything to STDERR (MCP host'lar böyle ister)
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

// DI
builder.Services.AddHttpClient();
builder.Services.AddSingleton<OpenApiService>();

// Read OPENAPI source from env or --openapi=... arg
var openApiSource = Environment.GetEnvironmentVariable("OPENAPI_URL")
                  ?? args.FirstOrDefault(a => a.StartsWith("--openapi=", StringComparison.OrdinalIgnoreCase))
                     ?.Split("=", 2)[1]
                  ?? "http://localhost:4000/swagger/Admin/swagger.json";

builder.Services.AddSingleton(new StartupOptions { OpenApiSource = openApiSource });

// Preload document on start (optional but handy)
builder.Services.AddHostedService<OpenApiPreloader>();

// MCP server via stdio; reflect tools in this assembly
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()     // stdio transport
    .WithToolsFromAssembly();       // discovers [McpServerTool] methods

await builder.Build().RunAsync();
