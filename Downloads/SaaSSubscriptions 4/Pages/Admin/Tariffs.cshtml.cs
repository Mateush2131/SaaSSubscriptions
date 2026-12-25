using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Admin;

public class TariffsModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public TariffsModel(ApplicationDbContext db) => _db = db;
    public List<Tariff> Tariffs { get; private set; } = new();
    [BindProperty] public string Id { get; set; } = "";
    [BindProperty] public string Name { get; set; } = "";
    [BindProperty] public decimal Price { get; set; }
    [BindProperty] public int UserLimit { get; set; }
    [BindProperty] public int TrialDays { get; set; }
    [BindProperty] public string NewId { get; set; } = "";
    [BindProperty] public string NewName { get; set; } = "";
    [BindProperty] public decimal NewPrice { get; set; }
    [BindProperty] public int NewUserLimit { get; set; } = 10;
    [BindProperty] public int NewTrialDays { get; set; } = 14;
    [TempData] public string? Message { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    public async Task OnGetAsync() => await LoadAsync();
    private async Task LoadAsync() => Tariffs = await _db.Tariffs.AsNoTracking().OrderBy(x => x.Price).ToListAsync();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        NewId = NewId.Trim(); NewName = NewName.Trim();
        if (string.IsNullOrWhiteSpace(NewId) || string.IsNullOrWhiteSpace(NewName) || NewPrice <= 0 || NewUserLimit <= 0 || NewTrialDays < 0)
        { ErrorMessage = "Проверьте название, цену, лимит и пробный период."; return RedirectToPage(); }
        if (await _db.Tariffs.AnyAsync(x => x.Id == NewId))
        { ErrorMessage = "Тариф с таким ID уже существует."; return RedirectToPage(); }
        _db.Tariffs.Add(new Tariff { Id = NewId, Name = NewName, Price = NewPrice, UserLimit = NewUserLimit, TrialDays = NewTrialDays, IsActive = true });
        _db.AuditLogs.Add(Audit("TARIFF_CREATED", NewId, $"Создан тариф {NewName}."));
        await _db.SaveChangesAsync(); Message = "Тариф создан."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync()
    {
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == Id);
        if (tariff is null) { ErrorMessage = "Тариф не найден."; return RedirectToPage(); }
        if (string.IsNullOrWhiteSpace(Name) || Price <= 0 || UserLimit <= 0 || TrialDays < 0)
        { ErrorMessage = "Проверьте название, цену, лимит и пробный период."; return RedirectToPage(); }
        tariff.Name = Name.Trim(); tariff.Price = Price; tariff.UserLimit = UserLimit; tariff.TrialDays = TrialDays;
        _db.AuditLogs.Add(Audit("TARIFF_UPDATED", Id, "Изменены параметры тарифа."));
        await _db.SaveChangesAsync(); Message = "Тариф обновлён."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(string id)
    {
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == id);
        if (tariff is null) { ErrorMessage = "Тариф не найден."; return RedirectToPage(); }
        tariff.IsActive = !tariff.IsActive;
        _db.AuditLogs.Add(Audit("TARIFF_STATUS_CHANGED", id, tariff.IsActive ? "Тариф включён." : "Тариф отключён."));
        await _db.SaveChangesAsync(); Message = "Состояние тарифа изменено."; return RedirectToPage();
    }

    // If a replacement tariff is selected, active subscriptions are moved to it and their payment history is kept.
    // If no replacement is selected, subscriptions on the deleted tariff and their dependent records are removed.
    public async Task<IActionResult> OnPostDeleteAsync(string id, string? replacementTariffId)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == id);
        if (tariff is null) { ErrorMessage = "Тариф не найден."; return RedirectToPage(); }
        Tariff? replacement = null;
        if (!string.IsNullOrWhiteSpace(replacementTariffId))
        {
            replacement = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == replacementTariffId && x.Id != id && x.IsActive);
            if (replacement is null) { ErrorMessage = "Тариф для переноса не найден или отключён."; return RedirectToPage(); }
        }
        var affected = await _db.Subscriptions.Where(x => x.TariffId == id || x.PendingTariffId == id).ToListAsync();
        var currentSubscriptions = affected.Where(x => x.TariffId == id).ToList();
        if (replacement is not null)
        {
            foreach (var subscription in currentSubscriptions) subscription.TariffId = replacement.Id;
            foreach (var subscription in affected.Where(x => x.PendingTariffId == id))
            { subscription.PendingTariffId = null; subscription.PendingTariffDate = null; }
        }
        else
        {
            foreach (var subscription in affected.Where(x => x.TariffId != id))
            { subscription.PendingTariffId = null; subscription.PendingTariffDate = null; }
            foreach (var subscription in currentSubscriptions)
            {
                _db.Payments.RemoveRange(await _db.Payments.Where(x => x.SubscriptionId == subscription.Id).ToListAsync());
                _db.StatusHistories.RemoveRange(await _db.StatusHistories.Where(x => x.SubscriptionId == subscription.Id).ToListAsync());
                _db.Notifications.RemoveRange(await _db.Notifications.Where(x => x.SubscriptionId == subscription.Id).ToListAsync());
                _db.Subscriptions.Remove(subscription);
            }
        }
        _db.Tariffs.Remove(tariff);
        var details = replacement is not null
            ? $"Удалён тариф {tariff.Name}; {currentSubscriptions.Count} подписок перенесено на {replacement.Name}, история платежей сохранена."
            : $"Удалён тариф {tariff.Name}; удалено подписок: {currentSubscriptions.Count}, вместе с зависимыми платежами и историей. Клиенты сохранены.";
        _db.AuditLogs.Add(Audit("TARIFF_DELETED", id, details));
        await _db.SaveChangesAsync(); await tx.CommitAsync();
        Message = replacement is not null
            ? $"Тариф удалён. Подписки перенесены на «{replacement.Name}», история платежей сохранена."
            : "Тариф удалён. Связанные подписки и их финансовая история удалены; клиенты сохранены.";
        return RedirectToPage();
    }

    private AuditLog Audit(string action, string id, string details) => new()
    { Actor = "ADMIN", Action = action, EntityId = id, IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(), Details = details, CreatedAtUtc = DateTime.UtcNow };
}
