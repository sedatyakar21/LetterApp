using MektupApp.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure.Notifications;

/// <summary>
/// Arka plan görevi: 5 dakikada bir, yönetimde seçilen saat geldiyse onaylanmamış üyelik raporunu kuyruğa ekler
/// (<see cref="UnconfirmedRegistrationReport"/>). Uygulama o saatte kapalıysa açıldığında gönderilir; aynı aralık iki kez raporlanmaz.
/// </summary>
public sealed class UnconfirmedRegistrationReportService(IServiceScopeFactory scopes, ILogger<UnconfirmedRegistrationReportService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<UnconfirmedRegistrationReport>()
                    .SendDueAsync(DateTime.UtcNow, stoppingToken);
                if (count > 0) logger.LogInformation("Onaylanmamış üyelik raporu kuyruğa eklendi: {Count} kişi.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Onaylanmamış üyelik raporu hazırlanamadı.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
