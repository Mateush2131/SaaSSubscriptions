using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;
using SaaSSubscriptions.Data;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Services;

public sealed record ExcelImportResult(int TariffsImported, int ClientsImported, int PaymentsImported, int IpEntriesImported, List<string> Errors);

public sealed class ExcelImportService
{
    private const int FirstDataRow = 5;
    private readonly ApplicationDbContext _db;
    private readonly ILogger<ExcelImportService> _logger;

    public ExcelImportService(ApplicationDbContext db, ILogger<ExcelImportService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<List<string>> ImportAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var result = await ImportDetailedAsync(stream, cancellationToken: cancellationToken);
        return result.Errors;
    }

    public async Task<ExcelImportResult> ImportDetailedAsync(
        Stream stream,
        string actor = "SYSTEM",
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var importedPayments = 0;
        var importedIps = 0;
        using var workbook = new XLWorkbook(stream);

        var tariffsSheet = GetRequiredSheet(workbook, "Тарифы");
        var clientsSheet = GetRequiredSheet(workbook, "Клиенты");
        var paymentsSheet = GetRequiredSheet(workbook, "Платежи");
        var ipSheet = GetRequiredSheet(workbook, "IP-доступ");
        _ = GetRequiredSheet(workbook, "Валидация импорта");

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var importedTariffs = new Dictionary<string, Tariff>(StringComparer.OrdinalIgnoreCase);
        var importedClients = new Dictionary<string, (Client Client, string TariffId, DateOnly Start, DateOnly LastPayment, DateOnly NextBilling, string Status)>(StringComparer.OrdinalIgnoreCase);
        var rejectedClientIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var existingTariffs = await _db.Tariffs.ToDictionaryAsync(x => x.Id, cancellationToken);
        foreach (var row in DataRows(tariffsSheet))
        {
            var rowId = Text(row, 2);
            try
            {
                var id = Text(row, 2);
                if (id.Length == 0 || Text(row, 3).Length == 0) continue;
                var tariff = new Tariff
                {
                    Id = id,
                    Name = Text(row, 3),
                    Price = Decimal(row, 4),
                    UserLimit = Integer(row, 5),
                    TrialDays = Integer(row, 6),
                    IsActive = Text(row, 7).Equals("Да", StringComparison.OrdinalIgnoreCase)
                };
                if (string.IsNullOrWhiteSpace(tariff.Name) || tariff.Price <= 0 || tariff.UserLimit <= 0 || tariff.TrialDays < 0)
                    throw new InvalidDataException("Проверьте название, цену, лимит и длительность пробного периода.");
                if (!importedTariffs.TryAdd(id, tariff))
                    throw new InvalidDataException($"Повторяется ID тарифа {id}.");
                if (existingTariffs.TryGetValue(id, out var existing))
                {
                    existing.Name = tariff.Name;
                    existing.Price = tariff.Price;
                    existing.UserLimit = tariff.UserLimit;
                    existing.TrialDays = tariff.TrialDays;
                    existing.IsActive = tariff.IsActive;
                    importedTariffs[id] = existing;
                }
                else
                {
                    _db.Tariffs.Add(tariff);
                    existingTariffs[id] = tariff;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or InvalidCastException or OverflowException)
            {
                errors.Add($"Тарифы, строка {row.RowNumber()} ({rowId}): {ex.Message}");
            }
        }
        await _db.SaveChangesAsync(cancellationToken);

        var existingClients = await _db.Clients.ToDictionaryAsync(x => x.Id, cancellationToken);
        var existingSubscriptions = await _db.Subscriptions.ToDictionaryAsync(x => x.ClientId, cancellationToken);
        foreach (var row in DataRows(clientsSheet))
        {
            var rowId = Text(row, 2);
            try
            {
                var id = Text(row, 2);
                if (id.Length == 0 || Text(row, 3).Length == 0) continue;
                var company = Text(row, 3);
                var tariffId = Text(row, 6);
                var start = Date(row, 7);
                var lastPayment = Date(row, 8);
                var nextBilling = Date(row, 9);
                var sourceStatus = Text(row, 10);

                if (company.Length == 0) throw new InvalidDataException("Не указано название компании.");
                if (!existingTariffs.ContainsKey(tariffId)) throw new InvalidDataException($"Тариф {tariffId} не найден.");
                if (nextBilling <= lastPayment)
                    throw new InvalidDataException($"Следующее списание ({nextBilling:dd.MM.yyyy}) должно быть позже последнего платежа ({lastPayment:dd.MM.yyyy}).");
                if (sourceStatus is not ("Активна" or "Приостановлена"))
                    throw new InvalidDataException("Недопустимый статус подписки.");
                if (importedClients.ContainsKey(id)) throw new InvalidDataException($"Повторяется ID клиента {id}.");

                var client = existingClients.TryGetValue(id, out var existingClient) ? existingClient : new Client { Id = id };
                client.Company = company;
                client.Contact = Text(row, 4);
                client.Email = Text(row, 5);
                if (existingClient is null) _db.Clients.Add(client);

                importedClients.Add(id, (client, tariffId, start, lastPayment, nextBilling, sourceStatus));
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or InvalidCastException or OverflowException)
            {
                if (rowId.Length > 0) rejectedClientIds.Add(rowId);
                errors.Add($"Клиенты, строка {row.RowNumber()} ({rowId}): {ex.Message}");
            }
        }
        await _db.SaveChangesAsync(cancellationToken);

        foreach (var entry in importedClients)
        {
            var data = entry.Value;
            var status = data.Status == "Приостановлена" ? "Suspended" : "Active";
            if (existingSubscriptions.TryGetValue(entry.Key, out var subscription))
            {
                var oldStatus = subscription.Status;
                subscription.TariffId = data.TariffId;
                subscription.StartDate = data.Start;
                subscription.NextBillingDate = data.NextBilling;
                subscription.Status = status;
                if (oldStatus != status)
                {
                    _db.StatusHistories.Add(new StatusHistory
                    {
                        Subscription = subscription,
                        OldStatus = oldStatus,
                        NewStatus = status,
                        Reason = "Состояние синхронизировано при импорте Excel",
                        Actor = actor,
                        ChangedAtUtc = DateTime.UtcNow
                    });
                }
            }
            else
            {
                var newSubscription = new Subscription
                {
                    ClientId = entry.Key,
                    TariffId = data.TariffId,
                    StartDate = data.Start,
                    NextBillingDate = data.NextBilling,
                    Status = status
                };
                _db.Subscriptions.Add(newSubscription);
                _db.StatusHistories.Add(new StatusHistory
                {
                    Subscription = newSubscription,
                    OldStatus = null,
                    NewStatus = status,
                    Reason = "Подписка создана при импорте Excel",
                    Actor = actor,
                    ChangedAtUtc = DateTime.UtcNow
                });
            }
        }
        await _db.SaveChangesAsync(cancellationToken);

        var existingPaymentIds = await _db.Payments
            .Where(x => x.ExternalId != null)
            .Select(x => x.ExternalId!)
            .ToListAsync(cancellationToken);
        var paymentIdSet = existingPaymentIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in DataRows(paymentsSheet))
        {
            var rowId = Text(row, 2);
            try
            {
                var externalId = Text(row, 2);
                if (externalId.Length == 0 || Text(row, 3).Length == 0) continue;
                if (!paymentIdSet.Add(externalId)) continue;

                var clientId = Text(row, 3);
                if (rejectedClientIds.Contains(clientId) || (!importedClients.ContainsKey(clientId) && !existingClients.ContainsKey(clientId)))
                    throw new InvalidDataException($"Клиент {clientId} не найден или его строка отклонена при импорте.");
                var amount = Decimal(row, 4);
                if (amount <= 0) throw new InvalidDataException("Сумма должна быть больше нуля.");
                var date = Date(row, 5);
                var method = Text(row, 6);
                var status = Text(row, 7);
                if (method is not ("Карта" or "Счёт")) throw new InvalidDataException("Недопустимый способ оплаты.");
                if (status is not ("Успешно" or "Ожидает" or "Возврат")) throw new InvalidDataException("Недопустимый статус платежа.");

                var subscription = await _db.Subscriptions.FirstOrDefaultAsync(x => x.ClientId == clientId, cancellationToken);
                if (subscription is null) throw new InvalidDataException("У клиента отсутствует подписка.");

                var alreadyIncludedInSubscription = importedClients.TryGetValue(clientId, out var clientData) &&
                    date <= clientData.LastPayment;

                _db.Payments.Add(new Payment
                {
                    ExternalId = externalId,
                    ClientId = clientId,
                    SubscriptionId = subscription.Id,
                    Amount = amount,
                    Date = date,
                    Method = method,
                    Status = status,
                    // Исторические успешные платежи уже учтены в датах подписки из листа «Клиенты».
                    IsProcessed = status == "Успешно" && alreadyIncludedInSubscription
                });
                importedPayments++;
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or InvalidCastException or OverflowException)
            {
                errors.Add($"Платежи, строка {row.RowNumber()} ({rowId}): {ex.Message}");
            }
        }
        await _db.SaveChangesAsync(cancellationToken);

        var existingIps = await _db.AllowedIps.Select(x => x.IpAddress).ToListAsync(cancellationToken);
        var ipSet = existingIps.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in DataRows(ipSheet))
        {
            var rowId = Text(row, 2);
            try
            {
                var ip = Text(row, 2);
                if (ip.Length == 0 || Text(row, 3).Length == 0) continue;
                if (!IPAddress.TryParse(ip, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
                    throw new InvalidDataException("Некорректный IPv4-адрес.");
                if (!ipSet.Add(ip)) throw new InvalidDataException("Такой IP-адрес уже существует.");
                var ttlText = Text(row, 6);
                var ttl = ttlText is "—" or "-" or "" ? 0 : int.Parse(ttlText, CultureInfo.InvariantCulture);
                if (ttl < 0) throw new InvalidDataException("TTL не может быть отрицательным.");
                _db.AllowedIps.Add(new AllowedIp
                {
                    IpAddress = ip,
                    Role = Text(row, 3),
                    Device = Text(row, 4),
                    Comment = Text(row, 5),
                    ExpiresAtUtc = ttl > 0 ? DateTime.UtcNow.AddHours(ttl) : null
                });
                importedIps++;
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or InvalidCastException or OverflowException)
            {
                errors.Add($"IP-доступ, строка {row.RowNumber()} ({rowId}): {ex.Message}");
            }
        }
        await _db.SaveChangesAsync(cancellationToken);

        _db.AuditLogs.Add(new AuditLog
        {
            Actor = actor,
            Action = "EXCEL_IMPORT",
            EntityId = "Workbook",
            IpAddress = ipAddress,
            CreatedAtUtc = DateTime.UtcNow,
            Details = $"Импорт завершён. Тарифов: {importedTariffs.Count}; клиентов: {importedClients.Count}; платежей: {importedPayments}; IP: {importedIps}; ошибок: {errors.Count}."
        });
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        foreach (var error in errors) _logger.LogWarning("Ошибка импорта: {ImportError}", error);
        return new ExcelImportResult(importedTariffs.Count, importedClients.Count, importedPayments, importedIps, errors);
    }

    private static IXLWorksheet GetRequiredSheet(XLWorkbook workbook, string name)
    {
        if (!workbook.TryGetWorksheet(name, out var worksheet))
            throw new InvalidDataException($"В книге отсутствует обязательный лист «{name}».");
        return worksheet;
    }

    private static IEnumerable<IXLRow> DataRows(IXLWorksheet worksheet) =>
        worksheet.Rows(FirstDataRow, worksheet.LastRowUsed()?.RowNumber() ?? FirstDataRow - 1)
            .Where(row => !row.Cell(2).IsEmpty());

    private static string Text(IXLRow row, int column) => row.Cell(column).GetString().Trim();
    private static decimal Decimal(IXLRow row, int column) => row.Cell(column).GetValue<decimal>();
    private static int Integer(IXLRow row, int column) => row.Cell(column).GetValue<int>();

    private static DateOnly Date(IXLRow row, int column)
    {
        var value = row.Cell(column).GetString().Trim();
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime))
            return DateOnly.FromDateTime(dateTime);
        throw new InvalidDataException($"Некорректная дата «{value}».");
    }
}
