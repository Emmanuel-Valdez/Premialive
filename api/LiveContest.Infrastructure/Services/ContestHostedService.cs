using LiveContest.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LiveContest.Infrastructure.Services;

public class ContestHostedService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ContestHostedService> _logger;

    public ContestHostedService(IServiceProvider serviceProvider, ILogger<ContestHostedService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Pequeño delay para que DB esté lista
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

        try
        {
            using var scope = _serviceProvider.CreateScope();
            var contestService = scope.ServiceProvider.GetRequiredService<IContestService>();
            await contestService.RecuperarConcursosActivosAsync(stoppingToken);
            _logger.LogInformation("ContestHostedService recuperacion completada");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en ContestHostedService recuperación");
        }
    }
}
