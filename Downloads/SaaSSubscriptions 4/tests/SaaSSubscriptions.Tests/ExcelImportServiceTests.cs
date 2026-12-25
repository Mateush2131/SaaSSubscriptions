using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Services;
using Xunit;

namespace SaaSSubscriptions.Tests;

public class ExcelImportServiceTests
{
    [Fact]
    public async Task ImportsValidRowsAndReportsKnownInvalidRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var service = new ExcelImportService(db, NullLogger<ExcelImportService>.Instance);
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Вариант-02-Подписки.xlsx");
        await using var stream = File.OpenRead(file);

        var result = await service.ImportDetailedAsync(stream);

        Assert.Equal(4, result.TariffsImported);
        Assert.Equal(17, result.ClientsImported);
        Assert.Equal(23, result.PaymentsImported);
        Assert.Equal(4, result.IpEntriesImported);
        Assert.Equal(17, await db.Subscriptions.CountAsync());
        Assert.Equal(23, await db.Payments.CountAsync());
        Assert.Contains(result.Errors, x => x.Contains("К-007", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, x => x.Contains("П-1043", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, x => x.Contains("П-1044", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, x => x.Contains("больше нуля", StringComparison.OrdinalIgnoreCase));
    }
}
