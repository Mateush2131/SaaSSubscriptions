using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Account;

public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private const string SessionClientKey = "PortalClientId";

    public IndexModel(ApplicationDbContext db) => _db = db;

    [BindProperty] public string LoginClientId { get; set; } = "";
    [BindProperty] public string LoginEmail { get; set; } = "";
    [BindProperty] public string SelectedTariffId { get; set; } = "";
    public Client? Client { get; private set; }
    public List<Payment> Payments { get; private set; } = new();
    public List<StatusHistory> History { get; private set; } = new();
    public List<Tariff> AvailableTariffs { get; private set; } = new();
    public string? Message { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync()
    {
        await LoadPortalAsync();
    }

    public async Task<IActionResult> OnPostLoginAsync()
    {
        var id = LoginClientId.Trim();
        var email = LoginEmail.Trim();
        var client = await _db.Clients.FirstOrDefaultAsync(x => x.Id == id && x.Email.ToLower() == email.ToLower());
        if (client is null)
        {
            ErrorMessage = "Клиент с такой комбинацией ID и email не найден. Проверьте данные или обратитесь к администратору.";
            return Page();
        }

        HttpContext.Session.SetString(SessionClientKey, client.Id);
        return RedirectToPage();
    }

    public IActionResult OnPostLogout()
    {
        HttpContext.Session.Remove(SessionClientKey);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostChangeTariffAsync()
    {
        var clientId = HttpContext.Session.GetString(SessionClientKey);
        if (string.IsNullOrWhiteSpace(clientId)) return RedirectToPage();

        var subscription = await _db.Subscriptions.Include(x => x.Client)
            .FirstOrDefaultAsync(x => x.ClientId == clientId);
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(x => x.Id == SelectedTariffId && x.IsActive);

        if (subscription is null || tariff is null)
        {
            ErrorMessage = "Не удалось найти подписку или выбранный активный тариф.";
            await LoadPortalAsync();
            return Page();
        }
        if (subscription.TariffId == tariff.Id)
        {
            ErrorMessage = "Этот тариф уже подключён.";
            await LoadPortalAsync();
            return Page();
        }

        subscription.PendingTariffId = tariff.Id;
        subscription.PendingTariffDate = subscription.NextBillingDate;
        _db.AuditLogs.Add(new AuditLog
        {
            Actor = $"CLIENT:{clientId}",
            Action = "TARIFF_CHANGE_REQUESTED",
            EntityId = subscription.Id.ToString(),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            CreatedAtUtc = DateTime.UtcNow,
            Details = $"Запрошена смена тарифа на {tariff.Id} ({tariff.Name}) с даты {subscription.NextBillingDate:dd.MM.yyyy}."
        });
        await _db.SaveChangesAsync();
        Message = "Смена тарифа запланирована. Текущий оплаченный период не изменён.";
        await LoadPortalAsync();
        return Page();
    }

    private async Task LoadPortalAsync()
    {
        var clientId = HttpContext.Session.GetString(SessionClientKey);
        if (string.IsNullOrWhiteSpace(clientId)) return;

        Client = await _db.Clients.AsNoTracking()
            .Include(x => x.Subscription).ThenInclude(x => x!.Tariff)
            .Include(x => x.Subscription).ThenInclude(x => x!.PendingTariff)
            .FirstOrDefaultAsync(x => x.Id == clientId);
        if (Client is null)
        {
            HttpContext.Session.Remove(SessionClientKey);
            return;
        }

        Payments = await _db.Payments.AsNoTracking()
            .Where(x => x.ClientId == clientId)
            .OrderByDescending(x => x.Date).Take(50).ToListAsync();
        if (Client.Subscription is not null)
        {
            History = await _db.StatusHistories.AsNoTracking()
                .Where(x => x.SubscriptionId == Client.Subscription.Id)
                .OrderByDescending(x => x.ChangedAtUtc).Take(30).ToListAsync();
        }
        AvailableTariffs = await _db.Tariffs.AsNoTracking()
            .Where(x => x.IsActive).OrderBy(x => x.Price).ToListAsync();
    }
}
