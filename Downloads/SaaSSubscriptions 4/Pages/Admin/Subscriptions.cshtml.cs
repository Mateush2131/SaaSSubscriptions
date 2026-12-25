using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Admin;

public class SubscriptionsModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public SubscriptionsModel(ApplicationDbContext db) => _db = db;
    public List<Subscription> Subscriptions { get; private set; } = new();
    public List<Tariff> Tariffs { get; private set; } = new();
    public List<Client> Clients { get; private set; } = new();
    [BindProperty] public int SubscriptionId { get; set; }
    [BindProperty] public string TariffId { get; set; } = "";
    [BindProperty] public string ClientId { get; set; } = "";
    [BindProperty] public DateOnly StartDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    [BindProperty] public DateOnly NextBillingDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddMonths(1));
    [BindProperty] public string Status { get; set; } = "Active";
    [TempData] public string? Message { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    public async Task OnGetAsync() => await LoadAsync();
    private async Task LoadAsync()
    {
        Subscriptions = await _db.Subscriptions.AsNoTracking().Include(x => x.Client).Include(x => x.Tariff).Include(x => x.PendingTariff).OrderBy(x => x.NextBillingDate).ToListAsync();
        Tariffs = await _db.Tariffs.AsNoTracking().OrderBy(x => x.Price).ToListAsync();
        Clients = await _db.Clients.AsNoTracking().OrderBy(x => x.Company).ToListAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        var client = await _db.Clients.FirstOrDefaultAsync(x => x.Id == ClientId);
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == TariffId && x.IsActive);
        if (client is null || tariff is null) { ErrorMessage = "Выберите существующего клиента и активный тариф."; return RedirectToPage(); }
        if (await _db.Subscriptions.AnyAsync(x => x.ClientId == ClientId)) { ErrorMessage = "У клиента уже есть подписка. Откройте её для редактирования."; return RedirectToPage(); }
        if (NextBillingDate <= StartDate) { ErrorMessage = "Дата списания должна быть позже даты начала."; return RedirectToPage(); }
        var sub = new Subscription { ClientId = ClientId, TariffId = TariffId, StartDate = StartDate, NextBillingDate = NextBillingDate, Status = "Active" };
        _db.Subscriptions.Add(sub);
        await _db.SaveChangesAsync();
        _db.StatusHistories.Add(new StatusHistory { SubscriptionId = sub.Id, OldStatus = null, NewStatus = "Active", Reason = "Создание подписки администратором", Actor = "ADMIN", ChangedAtUtc = DateTime.UtcNow });
        _db.AuditLogs.Add(Audit("SUBSCRIPTION_CREATED", sub.Id.ToString(), $"Создана подписка для {ClientId} на тариф {TariffId}."));
        await _db.SaveChangesAsync(); Message = "Подписка создана."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync()
    {
        var sub = await _db.Subscriptions.FirstOrDefaultAsync(x => x.Id == SubscriptionId);
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == TariffId);
        if (sub is null || tariff is null) { ErrorMessage = "Подписка или тариф не найдены."; return RedirectToPage(); }
        if (NextBillingDate <= StartDate) { ErrorMessage = "Дата списания должна быть позже даты начала."; return RedirectToPage(); }
        if (Status is not ("Active" or "Suspended")) { ErrorMessage = "Недопустимый статус."; return RedirectToPage(); }
        var oldStatus = sub.Status;
        var oldTariff = sub.TariffId;
        sub.TariffId = TariffId; sub.StartDate = StartDate; sub.NextBillingDate = NextBillingDate; sub.Status = Status;
        if (oldStatus != Status)
            _db.StatusHistories.Add(new StatusHistory { SubscriptionId = sub.Id, OldStatus = oldStatus, NewStatus = Status, Reason = "Изменение подписки администратором", Actor = "ADMIN", ChangedAtUtc = DateTime.UtcNow });
        _db.AuditLogs.Add(Audit("SUBSCRIPTION_UPDATED", sub.Id.ToString(), $"Обновлена подписка: тариф {oldTariff} → {TariffId}; статус {oldStatus} → {Status}."));
        await _db.SaveChangesAsync(); Message = "Подписка обновлена."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostScheduleTariffAsync()
    {
        var sub = await _db.Subscriptions.FirstOrDefaultAsync(x => x.Id == SubscriptionId);
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == TariffId && x.IsActive);
        if (sub is null || tariff is null) { ErrorMessage = "Подписка или активный тариф не найдены."; return RedirectToPage(); }
        if (sub.TariffId == tariff.Id) { ErrorMessage = "Этот тариф уже подключён."; return RedirectToPage(); }
        sub.PendingTariffId = tariff.Id; sub.PendingTariffDate = sub.NextBillingDate;
        _db.AuditLogs.Add(Audit("ADMIN_TARIFF_CHANGE_SCHEDULED", sub.Id.ToString(), $"Тариф {tariff.Id} будет применён {sub.NextBillingDate:dd.MM.yyyy}."));
        await _db.SaveChangesAsync(); Message = "Смена тарифа запланирована на следующий период."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(int id)
    {
        var sub = await _db.Subscriptions.FirstOrDefaultAsync(x => x.Id == id);
        if (sub is null) { ErrorMessage = "Подписка не найдена."; return RedirectToPage(); }
        var old = sub.Status; sub.Status = old == "Active" ? "Suspended" : "Active";
        _db.StatusHistories.Add(new StatusHistory { SubscriptionId = id, OldStatus = old, NewStatus = sub.Status, Reason = "Ручное изменение статуса администратором", Actor = "ADMIN", ChangedAtUtc = DateTime.UtcNow });
        _db.AuditLogs.Add(Audit("SUBSCRIPTION_STATUS_CHANGED", id.ToString(), $"{old} → {sub.Status}"));
        await _db.SaveChangesAsync(); Message = "Статус подписки изменён."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostExtendAsync(int id)
    {
        var sub = await _db.Subscriptions.FirstOrDefaultAsync(x => x.Id == id);
        if (sub is null) { ErrorMessage = "Подписка не найдена."; return RedirectToPage(); }
        var old = sub.Status; var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (sub.NextBillingDate < today) sub.NextBillingDate = today;
        sub.NextBillingDate = sub.NextBillingDate.AddMonths(1); sub.Status = "Active";
        if (old != "Active") _db.StatusHistories.Add(new StatusHistory { SubscriptionId = id, OldStatus = old, NewStatus = "Active", Reason = "Ручное продление администратором", Actor = "ADMIN", ChangedAtUtc = DateTime.UtcNow });
        _db.AuditLogs.Add(Audit("SUBSCRIPTION_EXTENDED", id.ToString(), "Продлена на один месяц."));
        await _db.SaveChangesAsync(); Message = "Подписка продлена на месяц."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var sub = await _db.Subscriptions.FirstOrDefaultAsync(x => x.Id == id);
        if (sub is null) { ErrorMessage = "Подписка не найдена."; return RedirectToPage(); }
        _db.Payments.RemoveRange(await _db.Payments.Where(x => x.SubscriptionId == id).ToListAsync());
        _db.StatusHistories.RemoveRange(await _db.StatusHistories.Where(x => x.SubscriptionId == id).ToListAsync());
        _db.Notifications.RemoveRange(await _db.Notifications.Where(x => x.SubscriptionId == id).ToListAsync());
        _db.Subscriptions.Remove(sub);
        _db.AuditLogs.Add(Audit("SUBSCRIPTION_DELETED", id.ToString(), $"Удалена подписка клиента {sub.ClientId} вместе с её платежами и историей."));
        await _db.SaveChangesAsync(); await tx.CommitAsync(); Message = "Подписка и связанные записи удалены. Клиент сохранён."; return RedirectToPage();
    }

    private AuditLog Audit(string action, string id, string details) => new() { Actor = "ADMIN", Action = action, EntityId = id, IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(), Details = details, CreatedAtUtc = DateTime.UtcNow };
}
