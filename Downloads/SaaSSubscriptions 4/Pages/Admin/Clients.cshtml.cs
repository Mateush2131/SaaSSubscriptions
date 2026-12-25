using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Admin;

public class ClientsModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public ClientsModel(ApplicationDbContext db) => _db = db;
    public List<Client> Clients { get; private set; } = new();
    [BindProperty] public string Id { get; set; } = "";
    [BindProperty] public string Company { get; set; } = "";
    [BindProperty] public string Contact { get; set; } = "";
    [BindProperty] public string Email { get; set; } = "";
    [BindProperty] public string NewId { get; set; } = "";
    [BindProperty] public string NewCompany { get; set; } = "";
    [BindProperty] public string NewContact { get; set; } = "";
    [BindProperty] public string NewEmail { get; set; } = "";
    [TempData] public string? Message { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    public async Task OnGetAsync() => await LoadAsync();
    private async Task LoadAsync() => Clients = await _db.Clients.AsNoTracking()
        .Include(x => x.Subscription).ThenInclude(x => x!.Tariff)
        .OrderBy(x => x.Company).ToListAsync();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        NewId = NewId.Trim(); NewCompany = NewCompany.Trim(); NewContact = NewContact.Trim(); NewEmail = NewEmail.Trim();
        if (string.IsNullOrWhiteSpace(NewId) || string.IsNullOrWhiteSpace(NewCompany) || string.IsNullOrWhiteSpace(NewEmail))
        { ErrorMessage = "Заполните ID, название компании и email."; return RedirectToPage(); }
        if (await _db.Clients.AnyAsync(x => x.Id == NewId))
        { ErrorMessage = "Клиент с таким ID уже существует."; return RedirectToPage(); }
        _db.Clients.Add(new Client { Id = NewId, Company = NewCompany, Contact = NewContact, Email = NewEmail });
        _db.AuditLogs.Add(Audit("CLIENT_CREATED", NewId, $"Создан клиент {NewCompany}."));
        await _db.SaveChangesAsync(); Message = "Клиент добавлен."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync()
    {
        var client = await _db.Clients.FirstOrDefaultAsync(x => x.Id == Id);
        if (client is null) { ErrorMessage = "Клиент не найден."; return RedirectToPage(); }
        if (string.IsNullOrWhiteSpace(Company) || string.IsNullOrWhiteSpace(Email))
        { ErrorMessage = "Компания и email обязательны."; return RedirectToPage(); }
        client.Company = Company.Trim(); client.Contact = Contact.Trim(); client.Email = Email.Trim();
        _db.AuditLogs.Add(Audit("CLIENT_UPDATED", Id, "Изменены данные клиента."));
        await _db.SaveChangesAsync(); Message = "Данные клиента обновлены."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(string id)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var client = await _db.Clients.FirstOrDefaultAsync(x => x.Id == id);
        if (client is null) { ErrorMessage = "Клиент не найден."; return RedirectToPage(); }
        var subscription = await _db.Subscriptions.FirstOrDefaultAsync(x => x.ClientId == id);
        if (subscription is not null)
        {
            var payments = await _db.Payments.Where(x => x.SubscriptionId == subscription.Id).ToListAsync();
            var history = await _db.StatusHistories.Where(x => x.SubscriptionId == subscription.Id).ToListAsync();
            var notifications = await _db.Notifications.Where(x => x.SubscriptionId == subscription.Id).ToListAsync();
            _db.Payments.RemoveRange(payments);
            _db.StatusHistories.RemoveRange(history);
            _db.Notifications.RemoveRange(notifications);
            _db.Subscriptions.Remove(subscription);
        }
        var remainingPayments = await _db.Payments.Where(x => x.ClientId == id).ToListAsync();
        _db.Payments.RemoveRange(remainingPayments);
        var ipEntries = await _db.AllowedIps.Where(x => x.ClientId == id).ToListAsync();
        foreach (var entry in ipEntries) entry.ClientId = null;
        _db.Clients.Remove(client);
        _db.AuditLogs.Add(Audit("CLIENT_DELETED", id, $"Удалён клиент {client.Company}; удалены его подписка и связанные платежи/история, IP-привязки отвязаны."));
        await _db.SaveChangesAsync(); await tx.CommitAsync();
        Message = "Клиент и связанные с ним данные удалены. Запись об удалении сохранена в журнале.";
        return RedirectToPage();
    }

    private AuditLog Audit(string action, string id, string details) => new()
    { Actor = "ADMIN", Action = action, EntityId = id, IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(), Details = details, CreatedAtUtc = DateTime.UtcNow };
}
