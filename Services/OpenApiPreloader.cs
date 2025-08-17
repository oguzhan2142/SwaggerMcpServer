using Microsoft.Extensions.Hosting;

namespace SwaggerMcpServer;

/// <summary>
/// Pre-load OpenAPI doc on server start so tools are ready immediately.
/// </summary>
public sealed class OpenApiPreloader : IHostedService
{
    private readonly OpenApiService _svc;
    private readonly StartupOptions _opt;

    public OpenApiPreloader(OpenApiService svc, StartupOptions opt)
    {
        _svc = svc;
        _opt = opt;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _svc.LoadAsync(_opt.OpenApiSource, cancellationToken);

    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
