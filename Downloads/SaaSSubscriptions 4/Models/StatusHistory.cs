namespace SaaSSubscriptions.Models;

public class StatusHistory
{
    public int Id { get; set; }
    public int SubscriptionId { get; set; }
    public string? OldStatus { get; set; }
    public string NewStatus { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime ChangedAtUtc { get; set; } = DateTime.UtcNow;
    public string Actor { get; set; } = "SYSTEM";

    public Subscription Subscription { get; set; } = null!;
}
