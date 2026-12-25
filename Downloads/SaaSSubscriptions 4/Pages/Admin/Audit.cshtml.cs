using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Admin;

public class AuditModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public AuditModel(ApplicationDbContext db) => _db = db;
    public List<AuditLog> Entries { get; private set; } = new();
    public List<StatusHistory> StatusChanges { get; private set; } = new();

    public async Task OnGetAsync()
    {
        Entries = await _db.AuditLogs.AsNoTracking()
            .OrderByDescending(x => x.CreatedAtUtc).Take(100).ToListAsync();
        StatusChanges = await _db.StatusHistories.AsNoTracking()
            .Include(x => x.Subscription).ThenInclude(x => x.Client)
            .OrderByDescending(x => x.ChangedAtUtc).Take(100).ToListAsync();
    }
}
