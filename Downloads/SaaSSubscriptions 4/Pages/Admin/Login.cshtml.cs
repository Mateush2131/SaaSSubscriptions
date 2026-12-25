using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace SaaSSubscriptions.Pages.Admin;

public class LoginModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    public LoginModel(IConfiguration configuration, IWebHostEnvironment environment)
    {
        _configuration = configuration;
        _environment = environment;
    }

    [BindProperty] public string Password { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? ErrorMessage { get; private set; }

    public IActionResult OnGet()
    {
        if (HttpContext.Session.GetString("AdminAuthenticated") == "true")
            return RedirectToPage("/Admin/Index");
        return Page();
    }

    public IActionResult OnPost()
    {
        var expected = _configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(expected) && _environment.IsDevelopment())
            expected = "DemoAdmin!2026";

        if (string.IsNullOrWhiteSpace(expected) || expected == "CHANGE_ME")
        {
            ErrorMessage = "Пароль администратора не настроен. Укажите Admin:Password в appsettings.Development.json.";
            return Page();
        }

        var suppliedBytes = Encoding.UTF8.GetBytes(Password);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var valid = suppliedBytes.Length == expectedBytes.Length && CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes);
        if (!valid)
        {
            ErrorMessage = "Неверный пароль.";
            return Page();
        }

        HttpContext.Session.SetString("AdminAuthenticated", "true");
        return Url.IsLocalUrl(ReturnUrl) ? Redirect(ReturnUrl!) : RedirectToPage("/Admin/Index");
    }

    public IActionResult OnPostLogout()
    {
        HttpContext.Session.Remove("AdminAuthenticated");
        return RedirectToPage("/Admin/Login");
    }
}
