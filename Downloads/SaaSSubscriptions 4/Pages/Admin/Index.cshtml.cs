using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Admin;

public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly SaaSSubscriptions.Services.PaymentService _paymentService;

    public IndexModel(ApplicationDbContext db, SaaSSubscriptions.Services.PaymentService paymentService)
    {
        _db = db;
        _paymentService = paymentService;
    }

    public List<Client> Clients { get; set; } = new();
    public List<Tariff> Tariffs { get; set; } = new();
    public List<Subscription> Subscriptions { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();
    public List<Notification> Notifications { get; set; } = new();
    public List<DailyPaymentSummary> PaymentTrend { get; set; } = new();
    public List<BillingDaySummary> BillingDays { get; set; } = new();
    public AuditLog? LatestMonitorRun { get; set; }
    public int PendingPaymentsCount { get; set; }
    public int SuspendedSubscriptionsCount { get; set; }
    public decimal SuccessfulPaymentsTotal { get; set; }

    public sealed record DailyPaymentSummary(DateOnly Date, decimal Amount);
    public sealed record BillingDaySummary(DateOnly Date, List<Subscription> Subscriptions)
    {
        public decimal Total => Subscriptions.Sum(x => x.Tariff.Price);
    }

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    [BindProperty] public string NewClientId { get; set; } = "";
    [BindProperty] public string NewCompany { get; set; } = "";
    [BindProperty] public string NewContact { get; set; } = "";
    [BindProperty] public string NewEmail { get; set; } = "";

    [BindProperty] public string NewTariffId { get; set; } = "";
    [BindProperty] public string NewTariffName { get; set; } = "";
    [BindProperty] public decimal NewTariffPrice { get; set; }
    [BindProperty] public int NewTariffUserLimit { get; set; } = 10;
    [BindProperty] public int NewTariffTrialDays { get; set; } = 14;

    [BindProperty] public string SubscriptionClientId { get; set; } = "";
    [BindProperty] public string SubscriptionTariffId { get; set; } = "";
    [BindProperty] public DateOnly SubscriptionStartDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    [BindProperty] public DateOnly SubscriptionNextBillingDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddMonths(1));

    public async Task OnGetAsync()
    {
        await LoadData();
    }

    private async Task LoadData()
    {
        Clients = await _db.Clients.AsNoTracking()
            .Include(x => x.Subscription)
            .OrderBy(x => x.Company).ToListAsync();

        Tariffs = await _db.Tariffs.AsNoTracking()
            .OrderBy(x => x.Price).ToListAsync();

        Subscriptions = await _db.Subscriptions.AsNoTracking()
            .Include(x => x.Client)
            .Include(x => x.Tariff)
            .OrderBy(x => x.NextBillingDate).ToListAsync();

        Payments = await _db.Payments.AsNoTracking()
            .Include(x => x.Client)
            .OrderByDescending(x => x.Date).Take(30).ToListAsync();

        Notifications = await _db.Notifications.AsNoTracking()
            .Include(x => x.Subscription)
            .ThenInclude(x => x.Client)
            .OrderByDescending(x => x.CreatedAtUtc).Take(20).ToListAsync();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var trendStart = today.AddDays(-6);
        var trendPayments = await _db.Payments.AsNoTracking()
            .Where(x => x.Status == "Успешно" && x.Date >= trendStart && x.Date <= today)
            .ToListAsync();
        PaymentTrend = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = trendStart.AddDays(offset);
                return new DailyPaymentSummary(date, trendPayments.Where(x => x.Date == date).Sum(x => x.Amount));
            }).ToList();

        BillingDays = Enumerable.Range(0, 7)
            .Select(offset => today.AddDays(offset))
            .Select(date => new BillingDaySummary(date,
                Subscriptions.Where(x => x.NextBillingDate == date && x.Status == "Active").ToList()))
            .ToList();

        PendingPaymentsCount = await _db.Payments.CountAsync(x => x.Status == "Ожидает");
        SuspendedSubscriptionsCount = Subscriptions.Count(x => x.Status == "Suspended");
        SuccessfulPaymentsTotal = await _db.Payments.AsNoTracking()
            .Where(x => x.Status == "Успешно")
            .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        LatestMonitorRun = await _db.AuditLogs.AsNoTracking()
            .Where(x => x.Action == "MONITOR_CHECK")
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync();
    }

    public async Task<IActionResult> OnPostCreateClientAsync()
    {
        NewClientId = NewClientId.Trim();
        NewCompany = NewCompany.Trim();
        NewContact = NewContact.Trim();
        NewEmail = NewEmail.Trim();

        if (string.IsNullOrWhiteSpace(NewClientId) ||
            string.IsNullOrWhiteSpace(NewCompany) ||
            string.IsNullOrWhiteSpace(NewEmail))
        {
            ErrorMessage = "Заполните ID, название компании и электронную почту.";
            return RedirectToPage();
        }

        if (await _db.Clients.AnyAsync(x => x.Id == NewClientId))
        {
            ErrorMessage = "Клиент с таким ID уже существует.";
            return RedirectToPage();
        }

        _db.Clients.Add(new Client
        {
            Id = NewClientId,
            Company = NewCompany,
            Contact = NewContact,
            Email = NewEmail
        });
        _db.AuditLogs.Add(CreateAudit("CLIENT_CREATED", NewClientId, $"Создан клиент {NewCompany}."));

        await _db.SaveChangesAsync();
        Message = "Клиент успешно добавлен.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCreateTariffAsync()
    {
        NewTariffId = NewTariffId.Trim();
        NewTariffName = NewTariffName.Trim();

        if (string.IsNullOrWhiteSpace(NewTariffId) ||
            string.IsNullOrWhiteSpace(NewTariffName) ||
            NewTariffPrice <= 0 ||
            NewTariffUserLimit <= 0 ||
            NewTariffTrialDays < 0)
        {
            ErrorMessage = "Проверьте данные тарифа. Цена и лимит должны быть больше нуля.";
            return RedirectToPage();
        }

        if (await _db.Tariffs.AnyAsync(x => x.Id == NewTariffId))
        {
            ErrorMessage = "Тариф с таким ID уже существует.";
            return RedirectToPage();
        }

        _db.Tariffs.Add(new Tariff
        {
            Id = NewTariffId,
            Name = NewTariffName,
            Price = NewTariffPrice,
            UserLimit = NewTariffUserLimit,
            TrialDays = NewTariffTrialDays,
            IsActive = true
        });
        _db.AuditLogs.Add(CreateAudit("TARIFF_CREATED", NewTariffId, $"Создан тариф {NewTariffName}."));

        await _db.SaveChangesAsync();
        Message = "Тариф успешно создан.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCreateSubscriptionAsync()
    {
        var client = await _db.Clients
            .FirstOrDefaultAsync(x => x.Id == SubscriptionClientId);

        var tariff = await _db.Tariffs
            .FirstOrDefaultAsync(x => x.Id == SubscriptionTariffId && x.IsActive);

        if (client == null || tariff == null)
        {
            ErrorMessage = "Выберите существующего клиента и активный тариф.";
            return RedirectToPage();
        }

        if (await _db.Subscriptions.AnyAsync(x => x.ClientId == client.Id))
        {
            ErrorMessage = "У этого клиента уже есть подписка.";
            return RedirectToPage();
        }

        if (SubscriptionNextBillingDate <= SubscriptionStartDate)
        {
            ErrorMessage = "Дата следующего списания должна быть позже даты начала.";
            return RedirectToPage();
        }

        var subscription = new Subscription
        {
            ClientId = client.Id,
            TariffId = tariff.Id,
            Status = "Active",
            StartDate = SubscriptionStartDate,
            NextBillingDate = SubscriptionNextBillingDate
        };

        _db.Subscriptions.Add(subscription);
        await _db.SaveChangesAsync();

        _db.StatusHistories.Add(new StatusHistory
        {
            SubscriptionId = subscription.Id,
            OldStatus = null,
            NewStatus = "Active",
            Reason = "Создание подписки через панель администратора",
            Actor = "ADMIN",
            ChangedAtUtc = DateTime.UtcNow
        });
        _db.AuditLogs.Add(CreateAudit("SUBSCRIPTION_CREATED", subscription.Id.ToString(), "Создана подписка через панель администратора."));

        await _db.SaveChangesAsync();
        Message = "Подписка создана.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleSubscriptionAsync(int id)
    {
        var subscription = await _db.Subscriptions.FindAsync(id);

        if (subscription == null)
        {
            ErrorMessage = "Подписка не найдена.";
            return RedirectToPage();
        }

        var oldStatus = subscription.Status;
        if (oldStatus == "Active")
            subscription.Status = "Suspended";
        else if (oldStatus == "Suspended")
            subscription.Status = "Active";
        else
        {
            ErrorMessage = "Изменение этого статуса недоступно.";
            return RedirectToPage();
        }

        _db.StatusHistories.Add(new StatusHistory
        {
            SubscriptionId = subscription.Id,
            OldStatus = oldStatus,
            NewStatus = subscription.Status,
            Reason = "Ручное изменение статуса администратором",
            Actor = "ADMIN",
            ChangedAtUtc = DateTime.UtcNow
        });
        _db.AuditLogs.Add(CreateAudit("SUBSCRIPTION_STATUS_CHANGED", subscription.Id.ToString(), $"Статус изменён: {oldStatus} → {subscription.Status}."));

        await _db.SaveChangesAsync();
        Message = "Статус подписки обновлён.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostExtendSubscriptionAsync(int id)
    {
        var subscription = await _db.Subscriptions.FindAsync(id);

        if (subscription == null)
        {
            ErrorMessage = "Подписка не найдена.";
            return RedirectToPage();
        }

        var oldStatus = subscription.Status;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (subscription.NextBillingDate < today)
            subscription.NextBillingDate = today;

        subscription.NextBillingDate = subscription.NextBillingDate.AddMonths(1);
        subscription.Status = "Active";

        if (oldStatus != "Active")
        {
            _db.StatusHistories.Add(new StatusHistory
            {
                SubscriptionId = subscription.Id,
                OldStatus = oldStatus,
                NewStatus = "Active",
                Reason = "Ручное продление администратором на один месяц",
                Actor = "ADMIN",
                ChangedAtUtc = DateTime.UtcNow
            });
        }
        _db.AuditLogs.Add(CreateAudit("SUBSCRIPTION_EXTENDED", subscription.Id.ToString(), "Подписка продлена администратором на один месяц."));

        await _db.SaveChangesAsync();
        Message = "Подписка продлена на один месяц.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostProcessPaymentAsync(int id)
    {
        var processed = await _paymentService.ProcessPaymentAsync(
            id,
            actor: "ADMIN",
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString());
        if (!processed)
            ErrorMessage = "Платёж не найден, уже обработан или не имеет статуса «Успешно».";
        else
            Message = "Платёж обработан, подписка продлена.";
        return RedirectToPage();
    }

    private AuditLog CreateAudit(string action, string entityId, string details) => new()
    {
        Actor = "ADMIN",
        Action = action,
        EntityId = entityId,
        IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
        CreatedAtUtc = DateTime.UtcNow,
        Details = details
    };
}
