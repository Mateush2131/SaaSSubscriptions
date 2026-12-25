using System.Data;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Domain;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Services;

public sealed class PaymentService
{
    private readonly ApplicationDbContext _db;

    public PaymentService(ApplicationDbContext db) => _db = db;

    public async Task<bool> ProcessPaymentAsync(
        int paymentId,
        string actor = "SYSTEM",
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var payment = await _db.Payments
            .Include(x => x.Subscription)
            .ThenInclude(x => x.PendingTariff)
            .FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken);

        if (payment is null || payment.IsProcessed || payment.Status != "Успешно")
            return false;

        var subscription = payment.Subscription;
        if (subscription.Status == "Cancelled")
            return false;

        var oldStatus = subscription.Status;
        var currentPeriodEnd = subscription.NextBillingDate;

        // Платёж в пределах текущего периода продлевает существующую дату на месяц.
        // Просроченный платёж начинает новый период от даты оплаты.
        subscription.NextBillingDate = SubscriptionRules.CalculateNextBillingDate(currentPeriodEnd, payment.Date);

        if (subscription.PendingTariffId is not null &&
            SubscriptionRules.ShouldApplyPendingTariff(subscription.PendingTariffDate, currentPeriodEnd))
        {
            subscription.TariffId = subscription.PendingTariffId;
            subscription.PendingTariffId = null;
            subscription.PendingTariffDate = null;
        }

        subscription.Status = "Active";
        payment.IsProcessed = true;

        if (!string.Equals(oldStatus, subscription.Status, StringComparison.Ordinal))
        {
            _db.StatusHistories.Add(new StatusHistory
            {
                SubscriptionId = subscription.Id,
                OldStatus = oldStatus,
                NewStatus = subscription.Status,
                Reason = $"Подписка возобновлена после успешного платежа {payment.ExternalId ?? payment.Id.ToString()}.",
                ChangedAtUtc = DateTime.UtcNow,
                Actor = actor
            });
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Actor = actor,
            Action = "PAYMENT_PROCESSED",
            EntityId = payment.Id.ToString(),
            IpAddress = ipAddress,
            CreatedAtUtc = DateTime.UtcNow,
            Details = $"Платёж {payment.ExternalId ?? payment.Id.ToString()} обработан; следующая дата списания: {subscription.NextBillingDate:yyyy-MM-dd}."
        });

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
