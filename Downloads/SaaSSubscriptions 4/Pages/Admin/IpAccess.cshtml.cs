using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Pages.Admin;

public class IpAccessModel : PageModel
{
    private readonly ApplicationDbContext _db; public IpAccessModel(ApplicationDbContext db)=>_db=db;
    public List<AllowedIp> Entries {get;private set;}=new();
    [BindProperty] public string IpAddress {get;set;}=""; [BindProperty] public string Role {get;set;}="Client"; [BindProperty] public string Device {get;set;}=""; [BindProperty] public string? Comment {get;set;} [BindProperty] public string? ClientId {get;set;} [BindProperty] public DateTime? ExpiresAt {get;set;}
    [TempData] public string? Message {get;set;} [TempData] public string? ErrorMessage {get;set;}
    public async Task OnGetAsync()=>await LoadAsync(); private async Task LoadAsync()=>Entries=await _db.AllowedIps.AsNoTracking().Include(x=>x.Client).OrderBy(x=>x.Role).ThenBy(x=>x.IpAddress).ToListAsync();
    public async Task<IActionResult> OnPostAddAsync(){IpAddress=IpAddress.Trim();if(!IPAddress.TryParse(IpAddress,out var parsed)||parsed.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork){ErrorMessage="Введите корректный IPv4-адрес.";return RedirectToPage();}if(Role is not ("Admin" or "Client" or "Denied")){ErrorMessage="Выберите допустимую роль.";return RedirectToPage();}if(await _db.AllowedIps.AnyAsync(x=>x.IpAddress==IpAddress)){ErrorMessage="Этот IP уже присутствует в списке.";return RedirectToPage();}if(!string.IsNullOrWhiteSpace(ClientId)&&!await _db.Clients.AnyAsync(x=>x.Id==ClientId)){ErrorMessage="Указанный клиент не найден.";return RedirectToPage();}_db.AllowedIps.Add(new AllowedIp{IpAddress=IpAddress,Role=Role,Device=Device.Trim(),Comment=Comment,ClientId=string.IsNullOrWhiteSpace(ClientId)?null:ClientId,ExpiresAtUtc=ExpiresAt?.ToUniversalTime()});_db.AuditLogs.Add(Audit("IP_ADDED",IpAddress,$"Добавлена IP-запись с ролью {Role}."));await _db.SaveChangesAsync();Message="IP-запись добавлена в базу.";return RedirectToPage();}
    public async Task<IActionResult> OnPostUpdateAsync(int id, string ipAddress, string role, string? device, string? comment, string? clientId, DateTime? expiresAt)
    {
        ipAddress = (ipAddress ?? "").Trim();
        if (!IPAddress.TryParse(ipAddress, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        { ErrorMessage = "Введите корректный IPv4-адрес."; return RedirectToPage(); }
        if (role is not ("Admin" or "Client" or "Denied"))
        { ErrorMessage = "Выберите допустимую роль."; return RedirectToPage(); }
        if (await _db.AllowedIps.AnyAsync(x => x.Id != id && x.IpAddress == ipAddress))
        { ErrorMessage = "Этот IP уже используется другой записью."; return RedirectToPage(); }
        if (!string.IsNullOrWhiteSpace(clientId) && !await _db.Clients.AnyAsync(x => x.Id == clientId))
        { ErrorMessage = "Указанный клиент не найден."; return RedirectToPage(); }
        var item = await _db.AllowedIps.FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) { ErrorMessage = "IP-запись не найдена."; return RedirectToPage(); }
        var oldIp = item.IpAddress;
        item.IpAddress = ipAddress; item.Role = role; item.Device = (device ?? "").Trim(); item.Comment = comment;
        item.ClientId = string.IsNullOrWhiteSpace(clientId) ? null : clientId;
        item.ExpiresAtUtc = expiresAt?.ToUniversalTime();
        _db.AuditLogs.Add(Audit("IP_UPDATED", ipAddress, $"Изменена IP-запись {oldIp} → {ipAddress}; роль {role}."));
        await _db.SaveChangesAsync(); Message = "IP-запись обновлена."; return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id){var item=await _db.AllowedIps.FirstOrDefaultAsync(x=>x.Id==id);if(item is null){ErrorMessage="Запись не найдена.";return RedirectToPage();}var ip=item.IpAddress;_db.AllowedIps.Remove(item);_db.AuditLogs.Add(Audit("IP_REMOVED",ip,"IP-запись удалена."));await _db.SaveChangesAsync();Message="IP-запись удалена.";return RedirectToPage();}
    private AuditLog Audit(string action,string id,string details)=>new(){Actor="ADMIN",Action=action,EntityId=id,IpAddress=HttpContext.Connection.RemoteIpAddress?.ToString(),Details=details,CreatedAtUtc=DateTime.UtcNow};
}
