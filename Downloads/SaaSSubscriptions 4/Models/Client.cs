namespace SaaSSubscriptions.Models;

public class Client
{
    public string Id { get; set; } = "";
    public string Company { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Email { get; set; } = "";

    public Subscription? Subscription { get; set; }
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<AllowedIp> AllowedIps { get; set; } = new List<AllowedIp>();
}
