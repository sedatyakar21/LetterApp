using MektupApp.Application.Radio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure.Notifications;

/// <summary>
/// Arka plan görevi: dakikada bir, iletim zamanı gelen radyo istek parçalarını iletir (<see cref="SongRequestForwarder"/>).
/// </summary>
public sealed class SongRequestForwardService(IServiceScopeFactory scopes, ILogger<SongRequestForwardService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<SongRequestForwarder>().SendDueAsync(DateTime.UtcNow, stoppingToken);
                if (count > 0) logger.LogInformation("{Count} istek parça işlendi.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "İstek parçalar iletilemedi.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
