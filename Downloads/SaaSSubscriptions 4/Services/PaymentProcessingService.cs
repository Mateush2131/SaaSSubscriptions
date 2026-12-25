namespace SaaSSubscriptions.Services;

// Совместимый фасад для старых вызовов. Вся бизнес-логика находится в PaymentService.
[Obsolete("Используйте PaymentService.")]
public sealed class PaymentProcessingService
{
    private readonly PaymentService _paymentService;

    public PaymentProcessingService(PaymentService paymentService) => _paymentService = paymentService;

    public Task<bool> ProcessPaymentAsync(int paymentId, CancellationToken cancellationToken = default) =>
        _paymentService.ProcessPaymentAsync(paymentId, cancellationToken: cancellationToken);
}
