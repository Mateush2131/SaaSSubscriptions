namespace SaaSSubscriptions.Models;

public class Subscription
{
    public int Id { get; set; }
    public string ClientId { get; set; } = "";
    public string TariffId { get; set; } = "";
    public string Status { get; set; } = "Active";
    public DateOnly StartDate { get; set; }
    public DateOnly NextBillingDate { get; set; }
    public string? PendingTariffId { get; set; }
    public DateOnly? PendingTariffDate { get; set; }

    public Client Client { get; set; } = null!;
    public Tariff Tariff { get; set; } = null!;
    public Tariff? PendingTariff { get; set; }

    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<StatusHistory> StatusHistory { get; set; } = new List<StatusHistory>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}
