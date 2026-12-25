using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Domain;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Services;

public sealed class SubscriptionMonitorService : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubscriptionMonitorService> _logger;

    public SubscriptionMonitorService(IServiceScopeFactory scopeFactory, ILogger<SubscriptionMonitorService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Мониторинг подписок запущен. Интервал проверки: {Interval} минут.", CheckInterval.TotalMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessSubscriptionsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка фоновой проверки подписок.");
            }

            try
            {
                await Task.Delay(CheckInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation("Мониторинг подписок остановлен.");
    }

    internal async Task ProcessSubscriptionsAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTime.UtcNow;

        var subscriptions = await db.Subscriptions
            .Where(x => x.Status == "Active")
            .ToListAsync(cancellationToken);

        var remindersCreated = 0;
        var suspended = 0;

        foreach (var subscription in subscriptions)
        {
            // Диапазон учитывает пропущенный запуск, но не создаёт напоминание после даты списания.
            if (SubscriptionRules.ShouldCreatePaymentReminder(subscription.NextBillingDate, today))
            {
                var exists = await db.Notifications.AnyAsync(x =>
                    x.SubscriptionId == subscription.Id &&
                    x.Type == "PAYMENT_REMINDER" &&
                    x.DueDate == subscription.NextBillingDate,
                    cancellationToken);

                if (!exists)
                {
                    db.Notifications.Add(new Notification
                    {
                        SubscriptionId = subscription.Id,
                        Type = "PAYMENT_REMINDER",
                        DueDate = subscription.NextBillingDate,
                        CreatedAtUtc = now
                    });
                    remindersCreated++;
                }
            }

            var daysOverdue = today.DayNumber - subscription.NextBillingDate.DayNumber;
            if (SubscriptionRules.IsOverdueBeyondGracePeriod(subscription.NextBillingDate, today))
            {
                var oldStatus = subscription.Status;
                subscription.Status = "Suspended";
                db.StatusHistories.Add(new StatusHistory
                {
                    SubscriptionId = subscription.Id,
                    OldStatus = oldStatus,
                    NewStatus = "Suspended",
                    Reason = $"Автоматическая приостановка: просрочка платежа {daysOverdue} дней (более 5 дней).",
                    ChangedAtUtc = now,
                    Actor = "SYSTEM"
                });
                db.AuditLogs.Add(new AuditLog
                {
                    Actor = "SYSTEM",
                    Action = "SUBSCRIPTION_SUSPENDED",
                    EntityId = subscription.Id.ToString(),
                    CreatedAtUtc = now,
                    Details = $"Просрочка: {daysOverdue} дней. IP отсутствует: действие выполнено фоновым сервисом, а не HTTP-запросом."
                });
                suspended++;
            }
        }

        db.AuditLogs.Add(new AuditLog
        {
            Actor = "SYSTEM",
            Action = "MONITOR_CHECK",
            EntityId = "Subscriptions",
            CreatedAtUtc = now,
            Details = $"Проверено подписок: {subscriptions.Count}; создано напоминаний: {remindersCreated}; приостановлено: {suspended}."
        });

        await db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation(
            "Проверка подписок завершена. Проверено: {Count}; создано напоминаний: {Reminders}; приостановлено: {Suspended}.",
            subscriptions.Count, remindersCreated, suspended);
    }
}
