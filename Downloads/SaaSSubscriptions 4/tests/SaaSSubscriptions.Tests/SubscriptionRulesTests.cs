using SaaSSubscriptions.Domain;
using Xunit;

namespace SaaSSubscriptions.Tests;

public class SubscriptionRulesTests
{
    [Fact]
    public void ReminderIsEligibleOnThirdDayBeforeDueDate() =>
        Assert.True(SubscriptionRules.ShouldCreatePaymentReminder(new DateOnly(2026, 12, 27), new DateOnly(2026, 12, 24)));

    [Fact]
    public void ReminderCanBeRecoveredAfterMissedRunBeforeDueDate() =>
        Assert.True(SubscriptionRules.ShouldCreatePaymentReminder(new DateOnly(2026, 12, 27), new DateOnly(2026, 12, 26)));

    [Fact]
    public void ReminderIsNotCreatedAfterDueDate() =>
        Assert.False(SubscriptionRules.ShouldCreatePaymentReminder(new DateOnly(2026, 12, 27), new DateOnly(2026, 12, 28)));

    [Fact]
    public void FiveDaysOverdueDoesNotSuspend() =>
        Assert.False(SubscriptionRules.IsOverdueBeyondGracePeriod(new DateOnly(2026, 12, 19), new DateOnly(2026, 12, 24)));

    [Fact]
    public void SixDaysOverdueSuspends() =>
        Assert.True(SubscriptionRules.IsOverdueBeyondGracePeriod(new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 24)));

    [Fact]
    public void PaymentWithinPeriodExtendsFromExistingBillingDate() =>
        Assert.Equal(new DateOnly(2027, 1, 27), SubscriptionRules.CalculateNextBillingDate(new DateOnly(2026, 12, 27), new DateOnly(2026, 12, 24)));

    [Fact]
    public void LatePaymentStartsNextPeriodFromPaymentDate() =>
        Assert.Equal(new DateOnly(2027, 1, 30), SubscriptionRules.CalculateNextBillingDate(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 30)));

    [Fact]
    public void PendingTariffAppliesAtOrBeforePeriodBoundary() =>
        Assert.True(SubscriptionRules.ShouldApplyPendingTariff(new DateOnly(2026, 12, 27), new DateOnly(2026, 12, 27)));
}
