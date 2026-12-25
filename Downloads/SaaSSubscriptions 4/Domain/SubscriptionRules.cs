namespace SaaSSubscriptions.Domain;

public static class SubscriptionRules
{
    public static bool ShouldCreatePaymentReminder(DateOnly dueDate, DateOnly today)
    {
        var daysUntilDue = dueDate.DayNumber - today.DayNumber;
        return daysUntilDue is >= 0 and <= 3;
    }

    public static bool IsOverdueBeyondGracePeriod(DateOnly dueDate, DateOnly today)
    {
        var daysOverdue = today.DayNumber - dueDate.DayNumber;
        return daysOverdue > 5;
    }

    public static DateOnly CalculateNextBillingDate(DateOnly currentBillingDate, DateOnly paymentDate)
    {
        return paymentDate <= currentBillingDate
            ? currentBillingDate.AddMonths(1)
            : paymentDate.AddMonths(1);
    }

    public static bool ShouldApplyPendingTariff(DateOnly? pendingTariffDate, DateOnly currentPeriodEnd)
    {
        return pendingTariffDate.HasValue && pendingTariffDate.Value <= currentPeriodEnd;
    }
}
