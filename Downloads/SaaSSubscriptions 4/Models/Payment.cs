namespace SaaSSubscriptions.Models;

public class Payment
{
    public int Id { get; set; }
    public string? ExternalId { get; set; }
    public string ClientId { get; set; } = "";
    public int SubscriptionId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly Date { get; set; }
    public string Method { get; set; } = "";
    public string Status { get; set; } = "Ожидает";
    public bool IsProcessed { get; set; }

    public Client Client { get; set; } = null!;
    public Subscription Subscription { get; set; } = null!;
}
