using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SaaSSubscriptions.Services;

namespace SaaSSubscriptions.Pages.Admin;

public class ImportModel : PageModel
{
    private readonly ExcelImportService _importService;
    private readonly ILogger<ImportModel> _logger;

    public ImportModel(ExcelImportService importService, ILogger<ImportModel> logger)
    {
        _importService = importService;
        _logger = logger;
    }

    [BindProperty] public IFormFile? Upload { get; set; }
    public List<string> Errors { get; private set; } = new();
    public int ErrorCount => Errors.Count;
    public string? ResultMessage { get; private set; }
    public int TariffsImported { get; private set; }
    public int ClientsImported { get; private set; }
    public int PaymentsImported { get; private set; }
    public int IpEntriesImported { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (Upload is null || Upload.Length == 0)
        {
            ModelState.AddModelError(nameof(Upload), "Выберите Excel-файл.");
            return Page();
        }
        if (Upload.Length > 10 * 1024 * 1024)
        {
            ModelState.AddModelError(nameof(Upload), "Размер файла не должен превышать 10 МБ.");
            return Page();
        }
        if (!Path.GetExtension(Upload.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(Upload), "Поддерживается только формат .xlsx.");
            return Page();
        }

        try
        {
            await using var stream = Upload.OpenReadStream();
            var result = await _importService.ImportDetailedAsync(
                stream,
                actor: "ADMIN",
                ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken: cancellationToken);
            Errors = result.Errors;
            TariffsImported = result.TariffsImported;
            ClientsImported = result.ClientsImported;
            PaymentsImported = result.PaymentsImported;
            IpEntriesImported = result.IpEntriesImported;
            ResultMessage = $"Импорт завершён. Тарифов: {TariffsImported}; клиентов: {ClientsImported}; платежей: {PaymentsImported}; IP-записей: {IpEntriesImported}; ошибок: {Errors.Count}.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не удалось импортировать Excel-файл {FileName}", Upload.FileName);
            ModelState.AddModelError(string.Empty, "Не удалось обработать файл. Проверьте структуру книги и обязательные листы.");
        }
        return Page();
    }
}
