using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Add(IPAddress.Loopback);
    options.KnownProxies.Add(IPAddress.IPv6Loopback);
});

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddHostedService<SubscriptionMonitorService>();
builder.Services.AddScoped<ExcelImportService>();
builder.Services.AddScoped<PaymentService>();

if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(builder.Configuration["Admin:Password"]))
    throw new InvalidOperationException("Configure Admin:Password before running outside Development.");

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.Use(async (context, next) =>
{
    var isAdminArea = context.Request.Path.StartsWithSegments("/Admin");
    var isLoginPage = context.Request.Path.StartsWithSegments("/Admin/Login");
    if (isAdminArea && !isLoginPage && context.Session.GetString("AdminAuthenticated") != "true")
    {
        var returnUrl = Uri.EscapeDataString(context.Request.Path + context.Request.QueryString);
        context.Response.Redirect($"/Admin/Login?ReturnUrl={returnUrl}");
        return;
    }
    await next();
});
app.UseAuthorization();
app.MapRazorPages();

app.Run();
