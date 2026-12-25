using MektupApp.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure.Notifications;

/// <summary>
/// Arka plan görevi: 30 saniyede bir, 2 dakikadır onay kodunu girmeyen yeni kayıtlar için yöneticiye e-posta kuyruğa ekler
/// (<see cref="UnconfirmedRegistrationAlert"/>). Aynı kişi için iki kez gönderilmez.
/// </summary>
public sealed class UnconfirmedRegistrationAlertService(IServiceScopeFactory scopes, ILogger<UnconfirmedRegistrationAlertService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<UnconfirmedRegistrationAlert>()
                    .SendDueAsync(DateTime.UtcNow, stoppingToken);
                if (count > 0) logger.LogInformation("Onaylanmamış üyelik uyarısı kuyruğa eklendi: {Count} kişi.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Onaylanmamış üyelik uyarısı hazırlanamadı.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
