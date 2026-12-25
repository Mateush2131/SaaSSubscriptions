using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Admin;

public class CalendarModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public CalendarModel(ApplicationDbContext db) => _db = db;
    public DateOnly Today { get; private set; }
    public List<DayGroup> Days { get; private set; } = new();
    public decimal TotalExpected { get; private set; }
    public int TotalSubscriptions => Days.Sum(x => x.Subscriptions.Count);

    public sealed record DayGroup(DateOnly Date, List<Subscription> Subscriptions)
    {
        public decimal Total => Subscriptions.Sum(x => x.Tariff.Price);
    }

    public async Task OnGetAsync()
    {
        Today = DateOnly.FromDateTime(DateTime.UtcNow);
        var end = Today.AddDays(6);
        var subscriptions = await _db.Subscriptions.AsNoTracking()
            .Include(x => x.Client).Include(x => x.Tariff)
            .Where(x => x.Status == "Active" && x.NextBillingDate >= Today && x.NextBillingDate <= end)
            .OrderBy(x => x.NextBillingDate).ThenBy(x => x.Client.Company)
            .ToListAsync();
        Days = Enumerable.Range(0, 7).Select(i =>
        {
            var date = Today.AddDays(i);
            return new DayGroup(date, subscriptions.Where(x => x.NextBillingDate == date).ToList());
        }).ToList();
        TotalExpected = Days.Sum(x => x.Total);
    }
}
