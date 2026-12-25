using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;
using SaaSSubscriptions.Services;

namespace SaaSSubscriptions.Pages.Admin;

public class PaymentsModel : PageModel
{
    private readonly ApplicationDbContext _db; private readonly PaymentService _paymentService;
    public PaymentsModel(ApplicationDbContext db, PaymentService paymentService){_db=db;_paymentService=paymentService;}
    public List<Payment> Payments {get;private set;}=new();
    public List<Client> Clients {get;private set;}=new();
    [BindProperty] public string ClientId {get;set;}=""; [BindProperty] public decimal Amount {get;set;} [BindProperty] public DateOnly PaymentDate {get;set;}=DateOnly.FromDateTime(DateTime.Today); [BindProperty] public string Method {get;set;}="Карта"; [BindProperty] public string Status {get;set;}="Ожидает";
    [TempData] public string? Message {get;set;} [TempData] public string? ErrorMessage {get;set;}
    public async Task OnGetAsync(){Payments=await _db.Payments.AsNoTracking().Include(x=>x.Client).OrderByDescending(x=>x.Date).ThenByDescending(x=>x.Id).Take(200).ToListAsync();Clients=await _db.Clients.AsNoTracking().Where(x=>x.Subscription!=null).OrderBy(x=>x.Company).ToListAsync();}

    public async Task<IActionResult> OnPostCreateAsync(){
        var client=await _db.Clients.Include(x=>x.Subscription).FirstOrDefaultAsync(x=>x.Id==ClientId);
        if(client?.Subscription is null){ErrorMessage="Выберите клиента с действующей подпиской.";return RedirectToPage();}
        if(Amount<=0||Method is not ("Карта" or "Счёт")||Status is not ("Успешно" or "Ожидает" or "Возврат")){ErrorMessage="Проверьте сумму, способ и статус платежа.";return RedirectToPage();}
        var payment=new Payment{ExternalId=$"MAN-{Guid.NewGuid():N}"[..16],ClientId=client.Id,SubscriptionId=client.Subscription.Id,Amount=Amount,Date=PaymentDate,Method=Method,Status=Status,IsProcessed=false};
        _db.Payments.Add(payment);_db.AuditLogs.Add(new AuditLog{Actor="ADMIN",Action="PAYMENT_CREATED",EntityId=payment.ExternalId,IpAddress=HttpContext.Connection.RemoteIpAddress?.ToString(),CreatedAtUtc=DateTime.UtcNow,Details=$"Создан платёж {Amount:N2} ₽ для клиента {client.Id}."});
        await _db.SaveChangesAsync();Message="Платёж создан. Успешный платёж можно обработать из таблицы.";return RedirectToPage();
    }
    public async Task<IActionResult> OnPostProcessAsync(int id){var ok=await _paymentService.ProcessPaymentAsync(id,"ADMIN",HttpContext.Connection.RemoteIpAddress?.ToString());if(ok)Message="Платёж обработан, подписка продлена.";else ErrorMessage="Платёж не найден, уже обработан или не имеет статуса «Успешно».";return RedirectToPage();}

    public async Task<IActionResult> OnPostUpdateAsync(int id, decimal amount, DateOnly date, string method, string status)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(x => x.Id == id);
        if (payment is null) { ErrorMessage = "Платёж не найден."; return RedirectToPage(); }
        if (payment.IsProcessed) { ErrorMessage = "Обработанный платёж нельзя редактировать: он уже повлиял на срок подписки."; return RedirectToPage(); }
        if (amount <= 0 || method is not ("Карта" or "Счёт") || status is not ("Успешно" or "Ожидает" or "Возврат"))
        { ErrorMessage = "Проверьте сумму, способ оплаты и статус."; return RedirectToPage(); }
        payment.Amount = amount; payment.Date = date; payment.Method = method; payment.Status = status;
        _db.AuditLogs.Add(new AuditLog { Actor="ADMIN", Action="PAYMENT_UPDATED", EntityId=id.ToString(), IpAddress=HttpContext.Connection.RemoteIpAddress?.ToString(), CreatedAtUtc=DateTime.UtcNow, Details=$"Изменён необработанный платёж: {amount:N2} ₽, {date:dd.MM.yyyy}, {method}, {status}." });
        await _db.SaveChangesAsync(); Message = "Платёж обновлён."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id){var payment=await _db.Payments.FirstOrDefaultAsync(x=>x.Id==id);if(payment is null){ErrorMessage="Платёж не найден.";return RedirectToPage();}if(payment.IsProcessed){ErrorMessage="Обработанный платёж нельзя удалить: он входит в историю расчётов.";return RedirectToPage();}var externalId=payment.ExternalId??payment.Id.ToString();_db.Payments.Remove(payment);_db.AuditLogs.Add(new AuditLog{Actor="ADMIN",Action="PAYMENT_DELETED",EntityId=externalId,IpAddress=HttpContext.Connection.RemoteIpAddress?.ToString(),CreatedAtUtc=DateTime.UtcNow,Details="Удалён необработанный платёж."});await _db.SaveChangesAsync();Message="Необработанный платёж удалён.";return RedirectToPage();}
    public async Task<IActionResult> OnPostSetStatusAsync(int id,string status){if(status is not ("Успешно" or "Ожидает" or "Возврат")){ErrorMessage="Недопустимый статус.";return RedirectToPage();}var payment=await _db.Payments.FirstOrDefaultAsync(x=>x.Id==id);if(payment is null){ErrorMessage="Платёж не найден.";return RedirectToPage();}if(payment.IsProcessed){ErrorMessage="Нельзя изменить статус уже обработанного платежа.";return RedirectToPage();}payment.Status=status;_db.AuditLogs.Add(new AuditLog{Actor="ADMIN",Action="PAYMENT_STATUS_CHANGED",EntityId=id.ToString(),IpAddress=HttpContext.Connection.RemoteIpAddress?.ToString(),CreatedAtUtc=DateTime.UtcNow,Details=$"Статус платежа изменён на {status}."});await _db.SaveChangesAsync();Message="Статус платежа обновлён.";return RedirectToPage();}
}
