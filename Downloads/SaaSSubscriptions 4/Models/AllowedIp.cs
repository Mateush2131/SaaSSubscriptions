namespace SaaSSubscriptions.Models;

public class AllowedIp
{
    public int Id { get; set; }
    public string IpAddress { get; set; } = "";
    public string Role { get; set; } = "Client";
    public string Device { get; set; } = "";
    public string? Comment { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public string? ClientId { get; set; }

    public Client? Client { get; set; }
}
