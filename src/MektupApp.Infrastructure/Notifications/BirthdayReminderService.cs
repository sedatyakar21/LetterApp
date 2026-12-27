using MektupApp.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure.Notifications;

/// <summary>
/// Arka plan görevi: 10 dakikada bir sorar; her gün sabah 9'dan sonra ertesi gün doğum günü olan üyeleri
/// tek e-postayla yöneticilere bildirir (<see cref="BirthdayReminder"/>). Aynı gün iki kez gönderilmez.
/// </summary>
public sealed class BirthdayReminderService(IServiceScopeFactory scopes, ILogger<BirthdayReminderService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<BirthdayReminder>().SendDueAsync(DateTime.UtcNow, stoppingToken);
                if (count > 0) logger.LogInformation("Doğum günü hatırlatması kuyruğa eklendi: {Count} üye.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Doğum günü hatırlatması hazırlanamadı.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
