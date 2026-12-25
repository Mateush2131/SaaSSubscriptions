namespace SaaSSubscriptions.Models;

public class Notification
{
    public int Id { get; set; }
    public int SubscriptionId { get; set; }
    public string Type { get; set; } = "";
    public DateOnly DueDate { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? SentAtUtc { get; set; }

    public Subscription Subscription { get; set; } = null!;
}
